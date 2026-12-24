// ============================================================
// CORE 5: Nội dung hướng dẫn, dùng chung cho bảng trên máy tính và bảng trong VR.
// Đổi phím ở đâu thì sửa ở đây.
// ============================================================
public static class HelpContent
{
    // Việc cần làm | phím
    public static readonly string[,] Desktop =
    {
        { "Đi lại", "W A S D" },
        { "Đi nhanh", "Giữ Shift" },
        { "Nhìn quanh", "Giữ chuột phải và rê" },
        { "Chọn món", "Bấm chuột trái" },
        { "Dời món", "Giữ chuột trái và kéo" },
        { "Xoay món", "Q, E (giữ để xoay từ từ)" },
        { "Đổi mẫu, đổi màu", "R, C" },
        { "Xóa món", "X" },
        { "Hoàn tác", "U" },
        { "Hủy, bỏ chọn, đóng bảng", "Esc" },

        { "AI dựng phòng", "T, khi chưa vào phòng" },
        { "AI sửa phòng", "G" },
        { "Đánh dấu chỗ cho AI", "Bấm vào sàn trống" },
        { "Thêm đồ", "Tab, hoặc 1 2 3 4" },
        { "Phòng trống mới", "N" },
        { "Lưu vào bản đang mở", "F5" },
        { "Lưu thành bản mới", "Shift + F5" },
        { "Thiết kế đã lưu", "F9" },
        { "Hướng dẫn", "F1" },
        { "Cài đặt", "F2" }
    };

    // Việc cần làm | nút trên tay cầm | phím thay thế khi chạy bộ giả lập trên máy tính
    public static readonly string[,] Vr =
    {
        { "Đi lại", "Cần gạt trái", "W A S D" },
        { "Nhìn quanh", "Quay đầu", "Giữ chuột phải và rê" },
        { "Mở, ẩn bảng", "Nút A hoặc X", "1" },
        { "Bấm nút trên bảng", "Cò (Trigger)", "T" },
        { "Chọn món, đánh dấu sàn", "Cò (Trigger)", "T" },
        { "Cầm và dời món", "Giữ nút cầm (Grip)", "Giữ G" },
        { "Xoay khi đang dời", "Cò, giữ để xoay từ từ", "T, giữ để xoay từ từ" },
        { "Món mới: đặt xuống", "Cò (Trigger)", "T" },
        { "Món mới: xoay", "Nút cầm, giữ để xoay từ từ", "G, giữ để xoay từ từ" },
        { "Món mới: hủy", "Nút A hoặc X", "1" },
        { "Kéo thanh, bảng lên xuống", "Chỉ vào rồi giữ nút cầm", "Chỉ vào rồi giữ G" },
        { "Đổi bàn phím ảo và thật", "Không cần, dùng cả hai", "F2 khi đang gõ" },
        { "Đổi màu trên vòng màu", "Gạt cần phải", "J, L hoặc lăn chuột" }
    };

    public const string VrNote = "Không có kính thì phần VR chạy bằng bộ giả lập: bàn phím và chuột thay cho tay cầm.";
}
