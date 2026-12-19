#pragma once
#include <string>

namespace ictckey {

// Chuyển đổi văn bản tiếng Việt: dựng sẵn/tổ hợp, bỏ dấu, đổi kiểu chữ.
// Mode: 0 NFC, 1 NFD, 2 bỏ dấu, 3 CHỮ HOA, 4 chữ thường,
//       5 Viết Hoa Chữ Cái Đầu, 6 viết hoa chữ cái đầu câu.
std::wstring TextConvert(const std::wstring& text, int mode);

extern const wchar_t* const ConvertModeNames[7];

} // namespace ictckey
