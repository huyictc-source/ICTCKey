# CHANGELOG — ICTC Key

## [0.6.0] — 2026-12-19

### Tính năng mới

**Bộ gõ**
- Thêm **Đặt dấu tự do** (FreeTone): đặt dấu thanh vào nguyên âm cuối cùng có dấu phụ. Ví dụ `oaf` → `òa`, `uyf` → `ùy`.
- Phím tắt toàn cục **Win + Shift + I** mở cửa sổ ICTC Key từ bất kỳ ứng dụng nào.

**Giao diện**
- Card bo tròn 7px + drop shadow + border 1px trên tất cả các trang.
- Toggle hiện đại: gradient track, knob shadow, xám rõ khi tắt.
- Nút **V xanh / E vàng** động trên top bar theo trạng thái bộ gõ.
- NavButton sidebar: pill indicator 3px bên trái mục đang chọn, hover tint.
- FlatButton bo tròn 6px.
- Icon tray gradient 3 điểm + glass highlight + shadow chữ.
- Top bar: separator dưới, padding tự điều chỉnh theo DPI.

**Rà soát văn bản**
- Highlight màu theo nhóm lỗi: đỏ (Chính tả), xanh dương (Diễn đạt), vàng (Từ lặp), tím (Viết tắt), xanh lá (Dấu câu).
- Thêm nhóm quy tắc **Viết tắt** (UBND, HĐND, GD&ĐT…).
- Thêm 30+ quy tắc Chính tả và Diễn đạt cho văn bản hành chính.
- **Bar chart** thống kê số lỗi theo nhóm sau khi Kiểm tra.
- Nút **Áp dụng tất cả** — áp dụng toàn bộ gợi ý từ cuối về đầu để offset không bị lệch.
- Nút **Xuất báo cáo** — lưu danh sách gợi ý ra file `.txt` hoặc `.csv`.

**Mẫu văn bản**
- **Tìm kiếm mờ** (fuzzy search): gõ ≥ 2 ký tự → tìm subsequence, sắp xếp theo điểm khớp.
- **AutoComplete** dropdown gợi ý tên mẫu và mã khi gõ.

**Trang Gõ phím**
- Phân nhóm rõ ràng: **Đặt dấu** / **Chính tả** / **Tương thích**.

**Hệ sinh thái ICTC**
- Layout nâng cấp: phần Danh mục dùng chung và Liên kết ứng dụng tách thành 2 nhóm rõ ràng.

**Khởi động**
- Lazy load 3 trang nặng (Mẫu văn bản, Rà soát, Hệ sinh thái): chỉ khởi tạo khi người dùng mở lần đầu.

### Phiên bản C++ (next/)

- Build với g++ -O2 -flto, static linked, không phụ thuộc .NET.
- Installer riêng: `ICTCKeyCpp-Setup-1.1.0.exe` (~1.5 MB).
- Pill indicator sidebar.
- Thêm nút Áp dụng tất cả và Xuất báo cáo trong trang Rà soát.
- Đồng bộ 50+ quy tắc rà soát với bản C#.

### Sửa lỗi

- Sửa `NullReferenceException` khi `SelectPage` được gọi trước khi lazy page được khởi tạo.
- Sửa `SettingRow` bo tròn không hiện khi child control che góc (dùng Region clip).
- Sửa toggle tắt không phân biệt với nền sáng (thêm border xám).

---

## [0.5.x] — trước 2026-12-19

Phiên bản nội bộ — xem commit log.

### Kiểm thử & Tự động hóa (bổ sung 2026-12-20)
- **Spinner "Đang kiểm tra"** khi rà soát văn bản dài (C#), tự tắt khi xong.
- Trang **Hệ thống bản C++**: thay checkbox bằng toggle row giống bản C# (label trái, toggle pill phải, hover).
- **Unit test** `tests/check-tests.ps1`: VietEngineChecks (Telex, VNI, dấu, Backspace, Unicode) và ProofreaderChecks (chính tả, diễn đạt, viết tắt, từ lặp, dấu câu, vùng được bảo vệ).
- Unit test C++ `next/tests/engine_test.cpp` dựng lại và đạt.
- **GitHub Actions CI** (`.github/workflows/ci.yml`): chạy unit test, build C# + installer, build C++ MinGW + installer, tải artifact.
