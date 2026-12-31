// cl /std:c++20 /EHsc tests/muse_visual_guard.cpp
#include "../build/muse-visual-guard.hpp"
#include <cassert>
#include <iostream>

using Guard = muse::VisualGuard;
using Tokens = Guard::Tokens;
static int checks = 0;

static void complete(const Tokens& expected, bool enabled) {
    Guard guard(enabled);
    Tokens tokens, sent;
    Guard::Emit emit = [&](int32_t id) { sent.push_back(id); };
    for (auto id : expected) {
        tokens.push_back(id);
        guard.push(tokens, emit);
        assert(sent.empty() || sent == tokens);
        if (!enabled) assert(sent == tokens);
    }
    guard.finish(tokens, emit);
    guard.finish(tokens, emit);
    assert(!guard.retry() && sent == expected);
    ++checks;
}

static void enumerate(Tokens& seq) {
    complete(seq, true);
    if (seq.size() == 7) return;
    for (int id : {0, 1, 2}) {
        seq.push_back(id);
        enumerate(seq);
        seq.pop_back();
    }
}

int main() {
    Tokens seq;
    enumerate(seq);
    for (int extra = 0; extra < 16; ++extra) {
        for (int first : {1, 2}) {
            Guard guard(true);
            Tokens tokens, sent;
            Guard::Emit emit = [&](int32_t id) { sent.push_back(id); };
            for (int n = 0; n < 32 + extra + (first != 2); ++n) {
                tokens.push_back(n ? 2 : first);
                guard.push(tokens, emit);
                assert(sent.empty());
                assert(guard.retry() == (n + 1 >= 32 + (first != 2)));
            }
            // A legitimate repeated prefix must survive a sequential replay.
            auto replay = tokens;
            replay.push_back(3);
            tokens.clear();
            Guard serial(false);
            for (auto id : replay) {
                tokens.push_back(id);
                serial.push(tokens, emit);
                assert(!serial.retry());
            }
            serial.finish(tokens, emit);
            assert(sent == replay);
            ++checks;
        }
    }
    Tokens code{1, 2, 3};
    code.insert(code.end(), 256, 4);
    complete(code, true);
    complete(Tokens(32, 5), true); // end of output at the threshold
    complete(Tokens(4096, 6), false);
    Guard no_stream(true);
    no_stream.push(Tokens{7}, {});
    no_stream.finish(Tokens{7}, {});
    std::cout << checks << " sequences verified\n";
}
