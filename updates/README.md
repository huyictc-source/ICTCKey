# Quy trình phát hành phiên bản mới (Auto-Release & Auto-Update)

Kho lưu trữ công khai: `huyictc-source/ICTCKey`  
Manifest cập nhật (HTTPS): `https://github.com/huyictc-source/ICTCKey/releases/latest/download/latest.json`

## Cách phát hành phiên bản mới (chỉ 2 bước)

1. **Tăng số phiên bản** trong [src/AssemblyInfo.cs](../src/AssemblyInfo.cs) (ví dụ `1.2.0.0` → `1.3.0.0`):
   ```csharp
   [assembly: AssemblyVersion("1.3.0.0")]
   [assembly: AssemblyFileVersion("1.3.0.0")]
   ```
2. **Commit & Push lên nhánh `main`:**
   ```powershell
   git add -A
   git commit -m "feat: mô tả nâng cấp v1.3.0"
   git push origin main
   ```

## Điều gì diễn ra tự động trên GitHub Actions (`.github/workflows/release.yml`)
1. Chạy unit test kiểm tra SemVer, SHA-512 và lõi bộ gõ.
2. Biên dịch `ICTCKey.exe` (.NET Framework 4.8) nhúng icon đa kích thước & metadata.
3. Đóng gói bộ cài Inno Setup `ICTCKey-Setup-<version>.exe` (cài đè mức người dùng, giữ nguyên 100% dữ liệu, hỗ trợ cài im lặng & tự mở lại app) và bản `ICTCKey-<version>-Portable.zip`.
4. Tính **SHA-512 (Base64)** + dung lượng tệp và sinh tệp `latest.json`.
5. Tự động tạo/cập nhật **GitHub Release `v<version>`** đính kèm cả 3 tệp.

## Trải nghiệm trên máy người dùng cuối
- Sau khi mở ICTC Key **3,5 giây**, ứng dụng tự đọc `latest.json` qua HTTPS.
- Nếu phát hiện `remoteVersion > currentVersion`: hiện chấm đỏ trên khay hệ thống, dòng nổi bật ở menu chuột phải và **Banner đầu cửa sổ chính**.
- Người dùng bấm **Tải cập nhật** → hiện tiến trình `%` → **bắt buộc xác thực SHA-512** → bấm **Khởi động lại & Cài vX.Y.Z** để tự đóng bản cũ, cài đè và tự mở lại bản mới.
