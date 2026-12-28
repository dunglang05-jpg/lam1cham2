namespace LamMotCham.Domain;

public sealed record ChecklistItem(string Id, string Title, string Detail, bool IsComplete = false);

public static class DefaultChecklist
{
    public static IReadOnlyList<ChecklistItem> Items { get; } =
    [
        new("windows-version", "Phiên bản Windows", "Kiểm tra phiên bản, dung lượng và hệ điều hành."),
        new("activation", "Kích hoạt Windows", "Kiểm tra trạng thái trong Cài đặt > Kích hoạt."),
        new("windows-update", "Cập nhật Windows", "Kiểm tra bản cập nhật và khởi động lại nếu cần."),
        new("drivers", "Trình điều khiển", "Kiểm tra Device Manager, không còn thiết bị báo lỗi."),
        new("security", "Windows Security", "Kiểm tra bảo vệ thời gian thực và trạng thái bảo mật."),
        new("firewall", "Tường lửa", "Xác nhận tường lửa đang bảo vệ thiết bị."),
        new("bitlocker", "Mã hóa ổ đĩa", "Kiểm tra trạng thái và bàn giao khóa khôi phục cho chủ máy khi cần."),
        new("time", "Ngày giờ", "Kiểm tra múi giờ Việt Nam và đồng hồ."),
        new("apps", "Ứng dụng", "Xác nhận các ứng dụng được khách hàng chọn."),
        new("storage", "Ổ đĩa", "Kiểm tra dung lượng và phân vùng dữ liệu."),
        new("wifi", "Wi-Fi", "Kết nối và thử truy cập mạng."),
        new("bluetooth", "Bluetooth", "Thử phát hiện hoặc ghép nối thiết bị."),
        new("battery", "Pin và sạc", "Kiểm tra trạng thái pin, sạc và nguồn."),
        new("speaker", "Loa", "Thử phát âm thanh."),
        new("mic", "Micro", "Thử thu âm."),
        new("webcam", "Webcam", "Mở camera và kiểm tra hình ảnh."),
        new("keyboard", "Bàn phím", "Thử các phím và bộ gõ."),
        new("touchpad", "Touchpad", "Kiểm tra di chuyển, nhấp và cuộn."),
        new("screen", "Màn hình", "Kiểm tra hiển thị và độ sáng."),
        new("usb", "Cổng kết nối", "Kiểm tra USB và các cổng cần bàn giao."),
        new("accessories", "Phụ kiện", "Đối chiếu sạc và phụ kiện đi kèm."),
        new("handover", "Bàn giao", "Hướng dẫn sử dụng, lưu thông tin cần thiết cho chủ máy.")
    ];
}
