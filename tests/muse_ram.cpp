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
    struct Image { int64_t start, n_rows; };
    std::vector<Image> images;
    assert(text_span(90000, &images) == 90000);
    images = {{84000, 1508}, {81000, 1508}};
    assert(text_span(90000, &images) == 80999);
    images.push_back({1, 100});
    assert(text_span(90000, &images) == 0);
    for (const auto image : std::vector<Image>{{0, 1}, {-1, 1}, {89999, 2}, {1, 0}, {90001, 1}}) {
        images = {image};
        assert(text_span(90000, &images) == 0);
    }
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

    // Simulate the five checkpoints of a long visual request without allocating their payloads.
    struct Snapshot {
        std::vector<int32_t> ids;
        bool draft;
        size_t bytes;
        size_t size() const { return bytes + ids.size()*sizeof(int32_t); }
    };
    std::list<Snapshot> snapshots;
    std::vector<int32_t> prompt(87722, 42);
    const size_t sizes[] = {153354240, 214695936, 276037632, 337379328, 442933248};
    size_t index = 0;
    for (int pos : {16384, 32768, 49152, 65536, 82176}) {
        Snapshot entry{{prompt.begin(), prompt.begin()+pos}, pos == 82176, sizes[index++]};
        assert(make_room(snapshots,live,text_cap,entry.size(),32));
        live += entry.size();
        snapshots.push_front(std::move(entry));
    }
    images = {{83000, 1508}};
    auto match = [&] { return longest(snapshots, prompt.data(), text_span(prompt.size(), &images), 4096); };
    assert(match()->ids.size() == 82176);
    prompt[75000] = 7;
    assert(match()->ids.size() == 65536);
    prompt[0] = 7;
    assert(match() == snapshots.end());
    prompt[0] = prompt[75000] = 42;
    images[0].start = 73000;
    assert(match()->ids.size() == 65536);
    images[0].start = 83000;
    assert(make_room(snapshots, live, limit(text_cap,live,5*GiB+150*MiB,9*GiB), 0, 33));
    assert(snapshots.size() == 1 && live == snapshots.front().size());
    assert(match()->ids.size() == 82176);
    assert(make_room(snapshots, live, limit(text_cap,live,10*GiB,2*GiB), 0, 33));
    assert(!live && match() == snapshots.end());
    assert(!make_room(snapshots, live, limit(text_cap,live,6*GiB,8*GiB), sizes[0], 32));
    assert(make_room(snapshots, live, limit(text_cap,live,8*GiB,8*GiB), sizes[0], 32));
}
