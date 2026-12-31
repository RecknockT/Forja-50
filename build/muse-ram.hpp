#pragma once
#include <algorithm>
#include <cstdint>
#include <utility>

namespace muse::ram {
constexpr uint64_t MiB = 1ull << 20;
constexpr uint64_t text_cap = 3072 * MiB;
constexpr uint64_t image_cap = 512 * MiB;

// Available memory already excludes the live cache. Shrink it under pressure.
inline uint64_t limit(uint64_t cap, uint64_t live, uint64_t physical, uint64_t commit) {
    const auto usable = [](uint64_t owned, uint64_t free, uint64_t reserve) {
        return owned + free > reserve ? owned + free - reserve : 0;
    };
    return std::min({cap, usable(live, physical, 6144 * MiB), usable(live, commit, 3072 * MiB)});
}

uint64_t allowance(uint64_t cap, uint64_t live);

// Only the text before the earliest embedding is identified by token IDs alone.
template<class Images>
int64_t text_span(int64_t n, const Images* images) {
    int64_t end = n;
    if (images) {
        for (const auto& image : *images) {
            if (image.start < 1 || image.start >= n || image.n_rows <= 0 || image.n_rows > n - image.start)
                return 0;
            end = std::min<int64_t>(end, image.start - 1);
        }
    }
    return end;
}

template<class List>
bool make_room(List& entries, size_t& live, uint64_t limit, uint64_t bytes, size_t max_count) {
    const auto room = bytes > limit ? limit : limit - bytes;
    while (!entries.empty() && (live > room || entries.size() >= max_count)) {
        live -= entries.back().size();
        entries.pop_back();
    }
    return bytes <= limit;
}

// The complete token sequence is the key. Never match on a chat name or hash alone.
template<class List>
auto longest(List& entries, const int32_t* tokens, int64_t n, int64_t tail) {
    auto best = entries.end();
    int64_t matched = 0;
    for (auto it = entries.begin(); it != entries.end(); ++it) {
        const auto pos = int64_t(it->ids.size());
        if (pos > matched && pos + (it->draft ? 1 : tail) <= n &&
            std::equal(it->ids.begin(), it->ids.end(), tokens)) {
            best = it;
            matched = pos;
        }
    }
    return best;
}
}  // namespace muse::ram
