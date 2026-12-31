#pragma once
#include <cstddef>
#include <cstdint>
#include <functional>
#include <vector>

namespace muse {
// The engine appends each token before calling push. Keep the tentative
// prefix in that same vector, so a retry cannot publish a partial answer.
class VisualGuard {
    bool holding;
    std::size_t run = 0;
public:
    using Tokens = std::vector<int32_t>;
    using Emit = std::function<void(int32_t)>;

    explicit VisualGuard(bool enabled) : holding(enabled) {}
    bool retry() const { return holding && run >= 32; }
    std::size_t repeated() const { return run; }

    void finish(const Tokens& tokens, const Emit& emit) {
        if (!holding) return;
        holding = false;
        if (emit) for (auto id : tokens) emit(id);
    }

    void push(const Tokens& tokens, const Emit& emit) {
        const auto n = tokens.size();
        run = n > 1 && tokens[n-2] == tokens.back() ? run + 1 : 1;
        if (!holding) {
            if (emit) emit(tokens.back());
        } else if (n >= 3 && run < n - 1) {
            finish(tokens, emit);
        }
    }
};
}
