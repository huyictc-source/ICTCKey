#pragma once
#include <map>
#include <memory>
#include <string>
#include <vector>

namespace ictckey {

// JSON DOM tối giản đủ cho settings/macro/snippet.
struct JsonValue {
    enum Type { Null, Bool, Number, String, Array, Object } type = Null;
    bool boolean = false;
    double number = 0;
    std::wstring string;
    std::vector<JsonValue> array;
    std::map<std::wstring, JsonValue> object;

    bool IsObject() const { return type == Object; }
    const JsonValue* Find(const wchar_t* key) const {
        if (type != Object)
            return nullptr;
        auto it = object.find(key);
        return it == object.end() ? nullptr : &it->second;
    }
};

bool JsonParse(const std::wstring& text, JsonValue& out);
std::wstring JsonWrite(const JsonValue& value, bool pretty = false);

} // namespace ictckey
