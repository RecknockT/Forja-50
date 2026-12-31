#include "chat.hpp"
#include <string>
#include <vector>

int main() {
    muse::ChatToolDef read;
    read.name = "read";
    muse::ChatToolDef group;
    group.name = "project";
    group.is_namespace = true;
    group.namespace_tools.push_back(read);
    const auto check = [](const std::vector<muse::ChatToolDef>& tools, bool direct) {
        const auto prompt = muse::render_chat_prompt({}, "high", tools);
        for (int i : {1, 2}) {
            const auto suffix = std::to_string(i);
            const auto expected = (direct ? "" : "example_tool_name_" + suffix + ".")
                                  + std::string("example_function_name_") + suffix;
            if (!prompt.contains("to=" + expected + "\n\n") ||
                !prompt.contains("<atem:invoke name=\"" + expected + "\">")) return false;
        }
        return !direct || !prompt.contains("example_tool_name_");
    };
    if (!check({read}, true)) return 1;
    if (!check({group}, false)) return 2;
    if (!check({read, group}, false)) return 3;
    if (muse::render_chat_prompt({}, "high", {}).contains("example_function_name_")) return 4;
    return 0;
}
