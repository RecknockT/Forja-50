// Compare BF16 projections with the reference implementation, including partial row groups.
#include "vision/gemm_cpu.hpp"
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <random>
#include <vector>

namespace muse {
void vision_tiles(const float*, const uint16_t*, float*, int, int, int, int);
}

int main() {
    if (!basalt::vision::cpu_has_bf16()) return 77;
    std::mt19937 rng(42);
    std::uniform_real_distribution<float> dist(-1.f, 1.f);
    constexpr int n = 128, k = 1536;
    std::vector<uint16_t> w(n*k), packed(n*k);
    for (int c = 0; c < n; ++c) {
        for (int d = 0; d < k; ++d) {
            float f = dist(rng);
            uint32_t bits;
            std::memcpy(&bits, &f, 4);
            w[c*k+d] = uint16_t(bits >> 16);
            packed[c/32*32*k + d/2*64 + c%32*2 + d%2] = w[c*k+d];
        }
    }
    float worst = 0;
    for (int m : {1, 4, 8, 12, 28, 32, 256}) {
        std::vector<float> x(m*k), y(m*n), ref(m*n);
        for (auto& v : x) v = dist(rng);
        basalt::vision::gemm_bf16w(x.data(), w.data(), ref.data(), m, n, k, 4, true);
        muse::vision_tiles(x.data(), packed.data(), y.data(), m, n, k, 4);
        for (int i = 0; i < m*n; ++i) {
            if (!std::isfinite(y[i])) return 1;
            worst = std::max(worst, std::abs(y[i]-ref[i]));
        }
    }
    std::printf("max absolute error: %.9g\n", worst);
    return worst > 0.001f;
}
