# ICTC Key 1.2

ICTC Key là ứng dụng Windows độc lập tích hợp bộ gõ tiếng Việt, tự sửa lỗi chính tả khi đang đánh máy, trợ lý AI, chuyển mã, rà soát văn bản, mẫu văn bản và liên kết ICTC. Toàn bộ mã nguồn và biểu tượng được viết mới bằng C# thuần trên .NET Framework 4.8, không phụ thuộc bộ gõ hay thư viện bên thứ ba.

## Cài đặt

- **Bộ cài đặt:** chạy `ICTCKey-Setup-1.2.2.exe` (cần Windows 10 1809+ x64 và .NET Framework 4.8).
- **Bản chạy ngay (Portable):** giải nén `ICTCKey-1.2.2-Portable.zip` và mở `ICTCKey.exe` (giữ `ICTCKey.exe.config` cùng thư mục).
- Dữ liệu cá nhân lưu tại `%LOCALAPPDATA%\ICTC\ICTCKey` (`settings.json` và `workspace.json`).

## Tính năng chính

- **Bộ gõ tiếng Việt tích hợp:** Telex, VNI, Telex đơn giản; Unicode dựng sẵn (NFC) và tổ hợp (NFD); đặt dấu kiểu mới/cũ; đặt dấu tự do; gõ nhanh (Quick Telex); tự viết hoa đầu câu; khôi phục phím từ sai; nhớ chế độ theo từng ứng dụng; danh sách ứng dụng tắt bộ gõ.
- **Tự sửa lỗi chính tả trực tiếp khi đang gõ:** 182 quy tắc đơn từ & cụm 2 từ theo ngữ cảnh, tự sửa lặp từ (trừ từ láy), bỏ khoảng trắng thừa trước dấu câu, hoàn tác 1 chạm bằng `Backspace`, hỗ trợ quy tắc cá nhân và từ loại trừ.
- **Trợ lý AI:** 6 tác vụ 1 chạm (Sửa chính tả & diễn đạt, Văn phong hành chính, Tóm tắt, Mở rộng, Dịch Việt ↔ Anh, Soạn theo yêu cầu). Hoạt động cục bộ không cần mạng, hoặc kết nối trực tiếp Google Gemini, OpenAI / API tương thích và Ollama cục bộ (API key chỉ lưu trên máy người dùng).
- **Bảng khay hệ thống kiểu Windows 11:** bấm chuột phải biểu tượng ở khay để chuyển nhanh V/E, Bật/Tắt, kiểu gõ, bảng mã, bật tắt nhanh Chính tả / Gõ tắt / Theo ứng dụng, mở Trợ lý AI, chuyển mã Clipboard, khởi động lại hoặc chạy quyền Admin.
- **Chuyển mã, Mẫu văn bản, Rà soát & Hệ sinh thái ICTC:** tìm nhanh bằng `Ctrl+F`, chuyển mã clipboard bằng `Ctrl+Shift+F6`, chủ đề Sáng / Tối / theo hệ thống.

## Biên dịch và đóng gói

Chạy `./build.ps1` để biên dịch ra `dist\ICTCKey.exe` (dùng `csc.exe` có sẵn của .NET Framework 4.8). Thêm `-RegenerateIcon` để tạo lại biểu tượng từ `assets\DrawIcon.cs`. Chạy `./build-setup.ps1` (với Inno Setup) để tạo bộ cài `dist\ICTCKey-Setup-1.2.2.exe`.

## Giấy phép

Phát hành theo giấy phép MIT — xem tệp [LICENSE](LICENSE).
