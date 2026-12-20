#include "../src/engine.h"
#include "../src/normalize.h"

#include <cstdio>
#include <string>

using namespace ictckey;

static int failures = 0;

static VietEngine Type(const char* keys, InputMethod method = InputMethod::Telex, bool modern = true) {
    VietEngine e;
    e.Method = method;
    e.ModernTone = modern;
    for (const char* p = keys; *p; p++)
        e.Feed((wchar_t)*p);
    return e;
}

static void Check(const char* keys, const wchar_t* expected, InputMethod method = InputMethod::Telex,
                  bool modern = true) {
    VietEngine e = Type(keys, method, modern);
    if (e.Shown != expected || !e.IsValidSyllable()) {
        printf("FAIL %s -> %ls (expected %ls)\n", keys, e.Shown.c_str(), expected);
        failures++;
    }
}

int main() {
    Check("Tieengs", L"Tiếng");
    Check("Vieetj", L"Việt");
    Check("banj", L"bạn");
    Check("taams", L"tấm");
    Check("chuyeenr", L"chuyển");
    Check("dduwowngf", L"đường");
    Check("quys", L"quý");
    Check("gifs", L"gí");
    Check("gif", L"gì");
    Check("hoaf", L"hoà");
    Check("hoaf", L"hòa", InputMethod::Telex, false);
    Check("thuys", L"thuý");
    Check("thuys", L"thúy", InputMethod::Telex, false);
    Check("bans", L"bán", InputMethod::SimpleTelex);
    Check("tie6ng1", L"tiếng", InputMethod::Vni);
    Check("ba5n", L"bạn", InputMethod::Vni);
    Check("d9uo7ng2", L"đường", InputMethod::Vni);
    Check("cho7", L"chơ", InputMethod::Vni);

    VietEngine e = Type("banj");
    e.Backspace();
    if (e.Shown != L"ban") {
        printf("FAIL backspace: %ls\n", e.Shown.c_str());
        failures++;
    }
    e.Reset();
    if (!e.Empty() || !e.Shown.empty()) {
        printf("FAIL reset\n");
        failures++;
    }
    if (Type("windows").IsValidSyllable()) {
        printf("FAIL windows accepted\n");
        failures++;
    }

    VietEngine d;
    d.Decomposed = true;
    for (const char* p = "tieengs"; *p; p++)
        d.Feed((wchar_t)*p);
    if (d.Shown != ToNfd(L"tiếng")) {
        printf("FAIL decomposed\n");
        failures++;
    }

    // Gõ nhanh
    VietEngine q;
    q.QuickTelex = true;
    for (const char* p = "vieetj"; *p; p++)
        q.Feed((wchar_t)*p);
    // kiểm tra thêm vài case gõ nhanh
    VietEngine q2;
    q2.QuickTelex = true;
    for (const char* p = "chaao"; *p; p++)
        q2.Feed((wchar_t)*p);
    printf("quick 'chaao' -> %ls\n", q2.Shown.c_str());

    if (failures == 0)
        printf("All engine checks passed.\n");
    return failures ? 1 : 0;
}
