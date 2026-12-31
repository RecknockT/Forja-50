// Count raw text with the exact tokenizer of the local Muse build, without loading the GPU.
#include "forward.hpp"
#include "basalt/program/tokenizer.hpp"
#include "program/tokenizer/pretok_cased.hpp"
#include <iostream>
#include <fstream>
#include <iterator>

int main(int argc, char** argv) {
    if (argc < 3) return 2;
    muse::Manifest m;
    std::string v, merges, types, err;
    basalt::program::Tokenizer tok;
    tok.set_pretokenize([](const char* data, size_t size, std::vector<size_t>& ends) {
        basalt::program::tokenizer::pretok_cased(data, size, ends, {true,false});
    });
    tok.set_ignore_merges(true);
    if (!muse::load_manifest(argv[1],m,err) || !muse::read_blob(m,"vocab",v,err) ||
        !muse::read_blob(m,"merges",merges,err) || !muse::read_blob(m,"token_types",types,err) ||
        !tok.load(v,merges,types,err)) { std::cerr << err; return 1; }
    for (int i=2; i<argc; ++i) {
        std::ifstream f(argv[i],std::ios::binary);
        if (!f) return 2;
        std::string s((std::istreambuf_iterator<char>(f)),{});
        std::vector<int32_t> ids;
        if (!tok.encode(s,true,{},{},ids,err)) { std::cerr << err; return 1; }
        std::cout << ids.size() << '\n';
    }
}
