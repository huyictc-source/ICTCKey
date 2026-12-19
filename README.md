# ICTC Key 0.6

ICTC Key là ứng dụng Windows độc lập: bộ gõ tiếng Việt tích hợp sẵn, mẫu văn bản, rà soát văn bản và liên kết ICTC. Không cần cài hoặc chạy bộ gõ nào khác. Giao diện phẳng hiện đại, đổi cài đặt là lưu ngay.

## Cài đặt

Mở [ICTCKey-Setup-0.6.0.exe](dist/ICTCKey-Setup-0.6.0.exe). Cần Windows x64 từ Windows 10 1809 và .NET Framework 4.8. Bộ cài chạy ngoại tuyến cho tài khoản hiện tại, tạo lối tắt Start Menu và có thể thêm lối tắt màn hình nền. Bộ cài chưa có chữ ký Authenticode. Gỡ tại **Settings → Apps → Installed apps → ICTC Key**. Thư viện và cấu hình cá nhân giữ tại `%LOCALAPPDATA%\ICTC\ICTCKey`.

## Giao diện

Bố cục kiểu EVKey 6: thanh trên cùng có nút **V/E**, **Bảng mã**, **Kiểu gõ** và công tắc **Bộ gõ**. Thanh bên gồm Gõ phím, Phím tắt, Gõ tắt, Ứng dụng, Chuyển mã, Mẫu văn bản, Rà soát, Hệ sinh thái, Hệ thống và Thông tin. Giao diện phẳng, có chủ đề sáng, tối hoặc theo Windows (mục **Hệ thống**). Mọi thay đổi lưu ngay.

## Bộ gõ tích hợp

- **Gõ phím:** Telex, VNI, Telex đơn giản; đặt dấu kiểu mới hoặc cũ; **gõ nhanh** (cc → ch, gg → gi, kk → kh, nn → ng, pp → ph, qq → qu, tt → th); tự viết hoa đầu câu; tự khôi phục phím với từ sai (như “windows”); cho phép f, j, w, z làm phụ âm; tắt tiếng Việt khi bàn phím không phải US. Có ô **Gõ thử** ngay trong trang.
- **Bảng mã:** Unicode dựng sẵn hoặc tổ hợp.
- **Phím tắt:** tổ hợp Ctrl, Shift, Alt, Win cộng một phím tuỳ chọn (A–Z, 0–9, F1–F12, Space) để đổi Việt/Anh; phím tắt riêng để chuyển mã clipboard (mặc định Ctrl + Shift + F6); âm thanh khi chuyển. Bấm biểu tượng ở khay hệ thống để đổi nhanh: V xanh là tiếng Việt, E vàng là tiếng Anh, xám là đang tắt. **Win + Shift + I** mở cửa sổ ICTC Key từ bất kỳ ứng dụng nào.
- **Gõ tắt:** thêm, sửa, xoá, nhập và xuất JSON, nhiều dòng; mở rộng bằng dấu cách; tuỳ chọn vẫn gõ tắt khi tắt tiếng Việt. Mẫu văn bản có nút **Thêm gõ tắt**.
- **Ứng dụng:** danh sách ứng dụng tắt bộ gõ (chọn từ tiến trình đang chạy), nhớ chế độ Việt/Anh theo từng ứng dụng và xem lại các mục đã nhớ.
- **Chuyển mã:** Unicode dựng sẵn ↔ tổ hợp, bỏ dấu, CHỮ HOA, chữ thường, Viết Hoa Chữ Cái Đầu, viết hoa đầu câu. Áp dụng cho ô văn bản, nội dung clipboard hoặc phím tắt. Chưa hỗ trợ TCVN3 và VNI Windows.
- **Hệ thống:** chủ đề, khởi động cùng Windows, mở thu nhỏ ở khay, đóng cửa sổ thì thu xuống khay.
- **Thông tin:** mở thư mục dữ liệu, xuất/nhập cài đặt, thiết lập mặc định.

Bộ gõ dùng hook bàn phím mức thấp và gửi kết quả bằng `SendInput`. Hook không hoạt động trong cửa sổ chạy quyền quản trị nếu ICTC Key chạy quyền thường. Chuyển bàn phím sang tiếng Anh khi chơi game hoặc dùng phần mềm có chống hook.
## Các trang khác

1. **Mẫu văn bản:** **Ctrl+F** tìm theo tên, nhóm, mã hoặc nội dung, kể cả khi gõ không dấu. **Sao chép mẫu**, điền trường dạng `{{tên trường}}` nếu có, rồi dán. **Nhập/Xuất JSON** để chuyển danh mục cá nhân.
2. **Rà soát:** dán nội dung, bấm **Kiểm tra**, chọn từng gợi ý rồi **Áp dụng gợi ý**. Nhận diện lỗi chính tả thường gặp trong văn bản hành chính, từ lặp, khoảng trắng thừa, dấu câu và cụm diễn đạt có thể rút gọn. Quy tắc bỏ qua địa chỉ web, email và số.
3. **Hệ sinh thái ICTC:** nạp [danh mục mẫu](examples/danh-muc-ictc.json) hoặc nhập địa chỉ HTTPS trực tiếp của JSON rồi **Cập nhật danh mục**. Thêm liên kết ICTC bằng địa chỉ HTTPS thực tế.

## Dữ liệu

Danh mục là JSON UTF-8 có `Version: 1`, mảng `Snippets` (`Id`, `Title`, `Group`, `Alias`, `Body`) và mảng `Links` (`Name`, `Url`). Tối đa 1 MB, 500 mẫu, 100 liên kết. Máy chủ trả trực tiếp HTTP 200, không chuyển hướng. Mẫu và liên kết nằm ở `workspace.json`, cài đặt bộ gõ và gõ tắt nằm ở `settings.json`, cùng thư mục `%LOCALAPPDATA%\ICTC\ICTCKey`.

## Biên dịch

Chạy `./build.ps1` (cần .NET Framework 4.8, dùng `csc.exe` có sẵn) để biên dịch các tệp trong `src` và `assets` ra `dist\ICTCKey.exe`. Dùng `-OutputPath` nếu bản chạy trong `dist` đang mở. Thêm `-RegenerateIcon` để tạo lại PNG và ICO. Kiểm tra quy tắc gõ bằng `./tests/check-engine.ps1`, kiểm tra mở cửa sổ bằng `dist\ICTCKey.exe --check-ui`. Chạy `dist\ICTCKey.exe --tray` để mở thu nhỏ ở khay. Tạo bộ cài bằng `./build-setup.ps1 -CompilerPath 'C:\duong-dan\ISCC.exe'` với Inno Setup.

## Mã tham khảo

Các thư mục `upstream-evkey`, `upstream-openkey`, `upstream-vkey` chỉ để đối chiếu quy tắc gõ và giao diện. ICTC Key không chứa và không chạy mã của chúng. Lõi gõ viết riêng trong `src/VietEngine.cs`, phần hook trong `src/InputHook.cs`.
