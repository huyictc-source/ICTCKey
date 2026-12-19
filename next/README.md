# ICTC Key 1.0 (C++)

Bản viết lại hoàn toàn bằng **C++ / Win32** (MinGW-w64, GCC), thay cho bản .NET ở thư mục gốc. Không cần .NET Framework — file exe duy nhất ~1.2 MB, chạy ngoại tuyến.

## Tính năng

- **Bộ gõ tiếng Việt** kiểu EVKey/UniKey: Telex, VNI, Telex đơn giản; dấu kiểu mới/cũ; gõ nhanh (cc→ch, gg→gi...); tự viết hoa đầu câu; tự khôi phục từ sai; Unicode dựng sẵn hoặc tổ hợp.
- **Hook bàn phím mức thấp** (`WH_KEYBOARD_LL` + `WH_MOUSE_LL`) và gửi kết quả bằng `SendInput`/`KEYEVENTF_UNICODE`.
- **Gõ tắt**: thêm/sửa/xoá/nhập/xuất JSON, mở rộng bằng Space, hoạt động cả khi đang tắt bộ gõ.
- **Phím tắt**: tổ hợp Ctrl/Shift/Alt/Win + phím tuỳ chọn để đổi Việt/Anh; phím tắt riêng chuyển mã clipboard (mặc định Ctrl+Shift+F6); tiếng bíp khi chuyển.
- **Chuyển mã**: Unicode dựng sẵn ↔ tổ hợp, bỏ dấu, CHỮ HOA, chữ thường, Viết Hoa Chữ Cái Đầu, viết hoa đầu câu — cho ô văn bản, clipboard hoặc phím tắt.
- **Ứng dụng**: loại trừ theo tiến trình, smart-switch nhớ chế độ Việt/Anh theo từng app.
- **Mẫu văn bản**: tìm kiếm không dấu, `{{trường}}`, nhập/xuất JSON.
- **Rà soát**: gợi ý chính tả, từ lặp, khoảng trắng, dấu câu.
- **Khay hệ thống**: icon V/E/tắt, menu chuột phải, balloon thông báo.
- **Hệ thống**: sáng/tối/theo Windows, khởi động cùng Windows, đóng cửa sổ thu xuống khay.
- Dữ liệu lưu tại `%LOCALAPPDATA%\ICTC\ICTCKey` (settings.json, workspace.json) — dùng chung định dạng với bản C#.

## Cấu trúc

```
next/
  build.ps1            # biên dịch bằng g++ (MinGW-w64)
  build-setup.ps1      # tạo bộ cài Inno Setup
  installer/ICTCKeyCpp.iss
  src/                 # toàn bộ mã nguồn C++
    engine.*           # lõi gõ tiếng Việt
    hook.*             # keyboard/mouse hook + SendInput
    settings.*         # cài đặt JSON
    ui*.*              # khung UI Win32 + các trang
    pages_*.cpp        # nội dung từng trang
    workspace.*        # mẫu văn bản
    proofreader.cpp    # rà soát văn bản
    tray.cpp           # khay hệ thống + chuyển mã clipboard
    main.cpp           # entry point, AppContext
  tests/engine_test.cpp # kiểm tra engine
  dist/ICTCKey.exe     # kết quả build
```

## Biên dịch

Cần toolchain MinGW-w64 (winlibs). Mặc định tìm trong `..\tools` (thư mục `tools/mingw64` của repo gốc); có thể truyền `-Toolchain <đường-dẫn-winlibs>`.

```powershell
./build.ps1                 # ra dist\ICTCKey.exe
./tests/build-test.ps1      # (nếu có) hoặc biên dịch engine_test.cpp tương tự
```

Kiểm tra engine:

```powershell
g++ -std=c++17 -O2 -o tests\engine_test.exe tests\engine_test.cpp src\engine.cpp src\normalize.cpp -luser32 -lversion
.\tests\engine_test.exe
```

Chạy thử giao diện: `dist\ICTCKey.exe --check-ui` (không bật bộ gõ). Chạy thu nhỏ ở khay: `--tray`.

## Bộ cài

```powershell
./build-setup.ps1   # cần Inno Setup 6/7, ra dist\ICTCKey-Setup-1.0.0.exe
```

## Khác biệt so với bản C#

- Không phụ thuộc .NET Framework; exe tĩnh (static libgcc/libstdc++).
- Cùng định dạng settings.json/workspace.json nên có thể chuyển cài đặt qua lại.
- Bộ icon được vẽ bằng GDI (chữ V/E trên nền màu) thay vì file .ico.
