namespace MiIALocal.Core;

public sealed partial class QwenVoice
{
    private const string Repository = "https://huggingface.co/eigami/qwen3-tts-voicedesign-onnx/resolve/9934ede663867aa9021ab0b2772202f1c466f188/";
    private static DownloadAsset Weight(string name, string hash, long bytes) =>
        new("qwen-tts-" + name, "Qwen3-TTS · " + name, Repository + name, hash, name, bytes);

    private static readonly DownloadAsset[] Model =
    [
        Weight("LICENSE", "62c7a1e35f56406896d7aa7ca52d0cc0d272ac022b5d2796e7d6905db8a3636a", 9723),
        Weight("embed.onnx", "5205aee292bf8cd7d7f44c43d47e69975d076e695ecb00c5791ee4b00630fc32", 2663),
        Weight("embed.onnx.data", "1664f7279a34e71f1d51cd2fdf205dd34041c31a8df835f52f3b572cd34f6b53", 681066496),
        Weight("frame.onnx", "572e13e99a951fffd869e8fff1d4f4f9d19a32782afd3a30a8e7fd93bc75ecfb", 1305002),
        Weight("frame.onnx.data", "4c6b24f1eb7e4915c88d9ff360f44f5e7a3bcbb837c464f710008e14a62e85d0", 208584704),
        Weight("merges.txt", "8831e4f1a044471340f7c0a83d7bd71306a5b867e95fd870f74d0c5308a904d5", 1671853),
        Weight("talker.onnx", "632ef286e7bc16250b55aa7d5c5e92173c42c63861c17f78f2f2c5ce10305df1", 772331),
        Weight("talker.onnx.data", "e19386d2440e008162077119504014568005ba2d4f65cd5cf4c8bfe515b7770d", 885202944),
        Weight("vocab.json", "ca10d7e9fb3ed18575dd1e277a2579c16d108e32f27439684afa0e10b1440910", 2776833),
        Weight("vocoder.onnx", "4e5095d6b40481c75edde53d14220e616f7cc5873945cc2c85b9c0a772057821", 444304),
        Weight("vocoder.onnx.data", "80e961291971c0c3e3aee657f4b4ab40eb7c264f3aae90a6233d68f2b9ca0ba7", 456219776),
    ];

    private static readonly DownloadAsset[] Packages =
    [
        new("qwen-tts-python", "Qwen3-TTS · python",
            "https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip",
            "4acbed6dd1c744b0376e3b1cf57ce906f9dc9e95e68824584c8099a63025a3c3", "python-3.12.10-embed-amd64.zip", 11133606),
        new("qwen-tts-numpy", "Qwen3-TTS · numpy",
            "https://files.pythonhosted.org/packages/d1/71/b1ce51834c21020d189332979d38ba7350eb6cd7ca8c8ec424a663b0ca6f/numpy-2.5.5-cp312-cp312-win_amd64.whl",
            "919eb420662b0b4ba34889df503f3d5329775b0c1d5f7e5f5af4fba8315b1e30", "numpy-2.5.5-cp312-cp312-win_amd64.whl", 12580189),
        new("qwen-tts-onnxruntime", "Qwen3-TTS · onnxruntime",
            "https://files.pythonhosted.org/packages/a9/3e/27039badc39a1b01628b6b40b1ff1bf4a886e6dfb2f311c483606b7c86f7/onnxruntime-1.32.0-cp312-cp312-win_amd64.whl",
            "efe7456952c243a05a53d5b8732953625144642c2f3989094277f6217f0c0c40", "onnxruntime-1.32.0-cp312-cp312-win_amd64.whl", 16698767),
        new("qwen-tts-tokenizers", "Qwen3-TTS · tokenizers",
            "https://files.pythonhosted.org/packages/d1/6c/24f074c9a0efb98e61b20aafe6b2641922d5db24e447d5d6daffd9e17555/tokenizers-0.23.3-cp310-abi3-win_amd64.whl",
            "1f0823bb00c5fdc98e487354d54dd55a03848d61a1a0bf29a68c77f24f3b26c3", "tokenizers-0.23.3-cp310-abi3-win_amd64.whl", 2872101),
        new("qwen-tts-packaging", "Qwen3-TTS · packaging",
            "https://files.pythonhosted.org/packages/ba/7b/5504f91c9c2733f693d7759e50ede5d27119d4da7e5836c46d3b5ff81d56/packaging-26.4-py3-none-any.whl",
            "81383611a09c1bc0b08b76e0fd5829d7c6824c65b27a6aee339da133f4233ea2", "packaging-26.4-py3-none-any.whl", 140049),
    ];
}
