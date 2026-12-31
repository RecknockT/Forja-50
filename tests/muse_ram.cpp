// Build in a developer shell with cl /std:c++20 /EHsc tests/muse_ram.cpp
#include "../build/muse-ram.hpp"
#include <cassert>
#include <list>
#include <vector>

struct Record {
    std::vector<int32_t> ids;
    bool draft;
    size_t size() const { return ids.size(); }
};

int main() {
    using namespace muse::ram;
    constexpr auto GiB = 1024 * MiB;
    assert(limit(text_cap, 0, 20*GiB, 10*GiB) == 3*GiB);
    assert(limit(image_cap, 0, 20*GiB, 10*GiB) == 512*MiB);
    assert(limit(text_cap, 2*GiB, 5*GiB, 8*GiB) == GiB);
    assert(limit(text_cap, 2*GiB, 9*GiB, 2*GiB) == GiB);
    assert(limit(text_cap, 2*GiB, 3*GiB, 2*GiB) == 0);
    std::list<Record> records{{{1,2},false}, {{1,2,3,4},true}, {{1,2,5},true}};
    const int32_t a[] = {1,2,3,4,5};
    const int32_t branch[] = {1,2,5,4,5};
    const int32_t change[] = {1,2,3,7,5};
    const int32_t different[] = {1,9,5,4,5};
    assert(longest(records,a,5,2)->size()==4);
    assert(longest(records,branch,5,2)->size()==3);
    assert(longest(records,change,5,2)->size()==2);
    assert(longest(records,different,5,2)==records.end());
    assert(longest(records,a,4,2)->size()==2);
    assert(longest(records,a,3,2)==records.end());
    size_t live=9;
    records.splice(records.begin(),records,longest(records,branch,5,2));
    assert(make_room(records,live,9,1,3));
    assert(live==5 && records.size()==2 && records.front().size()==3);
    assert(!make_room(records,live,8,12,3) && live==5);
    assert(make_room(records,live,0,0,3) && live==0 && records.empty());
    // Count and byte limits must both hold during alternating chats.
    for (int i=0;i<100;i++) {
        assert(make_room(records,live,64,1,32));
        records.push_front({{i},true});
        ++live;
        assert(live==records.size() && records.size()<=32);
    }
    assert(records.back().ids.front()==68);
    assert(make_room(records,live,12,0,33) && live==12);
    assert(records.back().ids.front()==88);
    assert(!make_room(records,live,0,1,32) && records.empty() && live==0);
}
