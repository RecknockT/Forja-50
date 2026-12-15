"""Qwen3-TTS VoiceDesign INT4. One JSON line in, length-prefixed mono PCM16 blocks out."""
import json
import os
import struct
import sys

os.environ["OMP_NUM_THREADS"] = "1"
os.environ["OPENBLAS_NUM_THREADS"] = "1"

import numpy as np
import onnxruntime as ort
from tokenizers import Regex, Tokenizer, models, pre_tokenizers

STYLES = {
    "qwen-tts-deep": "A mature man with a deep, resonant, warm voice, calm documentary narration with a neutral Latin American Spanish accent.",
    "qwen-tts-warm": "A warm adult woman with clear diction and an inviting storytelling rhythm, speaking Argentine Spanish with a gentle Buenos Aires accent.",
}
TTS_PAD, TTS_BOS, TTS_EOS = 151671, 151672, 151673
CODEC_PAD, CODEC_BOS, CODEC_EOS = 2148, 2149, 2150
BLOCK, OVERLAP, SAMPLES = 24, 8, 1920

tokenizer = Tokenizer(models.BPE.from_file("vocab.json", "merges.txt"))
tokenizer.pre_tokenizer = pre_tokenizers.Sequence([
    pre_tokenizers.Split(Regex(
        r"(?i:'s|'t|'re|'ve|'m|'ll|'d)|[^\r\n\p{L}\p{N}]?\p{L}+|\p{N}| ?[^\s\p{L}\p{N}]+[\r\n]*|\s*[\r\n]+|\s+(?!\S)|\s+"
    ), behavior="isolated"),
    pre_tokenizers.ByteLevel(add_prefix_space=False, use_regex=False),
])

ort.set_global_thread_pool_sizes(6, 1)
options = ort.SessionOptions()
options.use_per_session_threads = False
options.enable_cpu_mem_arena = False


def load(name):
    return ort.InferenceSession(name + ".onnx", sess_options=options, providers=["CPUExecutionProvider"])


embed, talker, frame, vocoder = map(load, ["embed", "talker", "frame", "vocoder"])


def send(data):
    sys.stdout.buffer.write(struct.pack("<I", len(data)))
    sys.stdout.buffer.write(data)
    sys.stdout.buffer.flush()


def decode(codes, count):
    # Keep the previous eight frames as context but never play them twice.
    window = codes[-(count + OVERLAP):]
    samples = vocoder.run(None, {"codes": np.array(window, np.int64).T[None, :, :]})[0].ravel()
    audio = samples[(len(window) - count) * SAMPLES:]
    send((np.clip(audio, -1, 1) * 32767).astype("<i2").tobytes())


def encode(text):
    return tokenizer.encode(text).ids


def generate(style, text):
    rng = np.random.default_rng(8100)
    ids = [151644] + encode("user\n" + style) + [151645] + encode("\n") + [151644] + encode("assistant\n")
    # The ONNX embed graph uses -1 to mask absent text or codec inputs.
    codec = [-1] * len(ids)
    words = encode(text) + [TTS_EOS]
    ids += [TTS_PAD] * 4 + [TTS_BOS] + words + [TTS_PAD]
    codec += [2154, 2156, 2054, 2157, CODEC_PAD] + [CODEC_PAD] * len(words) + [CODEC_BOS]
    x = embed.run(None, {"text_ids": np.array(ids + [TTS_PAD], np.int64),
                         "codec_ids": np.array(codec + [-1], np.int64)})[0]
    pad, rows = x[-1], x[None, :-1, :]
    keys = values = np.zeros((28, 1, 8, 0, 128), np.float32)
    codes, seen = [], set()
    for i in range(460):
        logits, hidden, keys, values = talker.run(None, {"rows": rows, "past_keys": keys, "past_values": values})
        scores = logits[0]
        eos = scores[CODEC_EOS]
        scores[2048:] = -np.inf
        if i > 4:
            scores[CODEC_EOS] = eos
        if seen:
            index = list(seen)
            scores[index] = np.where(scores[index] < 0, scores[index] * 1.05, scores[index] / 1.05)
        top = np.argsort(scores)[-50:][::-1]
        probs = np.exp((scores[top] - scores[top[0]]) / 0.9)
        probs /= probs.sum()
        first = int(top[min(49, np.searchsorted(probs.cumsum(), rng.random()))])
        if first == CODEC_EOS:
            break
        seen.add(first)
        rest, row = frame.run(None, {"hidden": hidden, "first": np.array([first], np.int64),
                                     "uniforms": rng.random(15, dtype=np.float32),
                                     "temperature": np.array([0.9], np.float32)})
        rows = (row + pad)[None, None, :]
        codes.append([first] + rest.tolist())
        if len(codes) % BLOCK == 0:
            decode(codes, BLOCK)
    else:
        raise RuntimeError("Voice generation exceeded its frame budget")
    if len(codes) % BLOCK:
        decode(codes, len(codes) % BLOCK)
    send(b"")


for line in sys.stdin.buffer:
    request = json.loads(line)
    generate(STYLES[request["voice"]], request["text"])
