# Làm 1 Chạm — Laptop Setup
Ứng dụng Windows WPF .NET 10, tiếng Việt, portable x64. Bản 0.3.1 Preview.

Giao diện: bảng điều khiển màu xanh navy/indigo, icon Segoe MDL2 Assets, các thẻ ứng dụng và chức năng, tiến trình theo số tác vụ xử lý, trạng thái kết quả, thanh dung lượng đọc từ ổ và checklist cập nhật theo lựa chọn. Không thêm runtime giao diện bên ngoài.

## Chức năng
- 13 phần mềm được chọn từ danh mục ID WinGet cố định; cài tuần tự và xác minh lại qua WinGet. Cần App Installer.
- Thiết lập Windows cơ bản: múi giờ, đồng bộ, biểu tượng Desktop, extension, Explorer, Taskbar Win11, Office shortcut, Advertising ID, Balanced power.
- Đọc thông tin thiết bị, dung lượng ổ, trạng thái BitLocker, tài khoản; đổi tên máy có xác nhận.
- Quét xem trước ổ C/D; chỉ cho phép lập phương án khi có điều kiện xác minh. **Không ghi phân vùng trong bản preview**.
- Quét/dọn file tạm cũ trong danh mục cho phép; không xóa dữ liệu cá nhân, không dọn Recycle Bin tự động.
- Checklist 22 mục do kỹ thuật viên đánh dấu, lưu JSON và xuất CSV.
- Nhật ký kết quả; các công cụ Windows Update, Windows Security, McAfee và tài khoản mở trang Cài đặt hoặc hướng dẫn.
- Website Node.js thuần ở `website/` (Cloudflare Pages, EXE qua GitHub Release).

## Chưa triển khai hoặc chưa mở
Chia ổ C/D thực tế, gỡ McAfee tự động, quản lý BitLocker (chỉ đọc), thiết lập nâng cao phụ thuộc driver, tự cập nhật, quản lý tài khoản/giấy phép Pro. Không vô hiệu hóa bảo vệ hệ thống. Không kích hoạt Office hoặc phần mềm trái phép.

## Build / kiểm thử
```powershell
dotnet restore LamMotCham.slnx
dotnet build LamMotCham.slnx -c Release
dotnet run --project tests/LamMotCham.Tests -c Release
```
Workflow GitHub Actions build Windows, chạy kiểm tra logic không sửa máy, build website, sau đó tạo GitHub prerelease có EXE self-contained và SHA-256. Không có chứng thư ký số. Chỉ dùng bản thử nghiệm trên máy thử/VM trước khi bàn giao. Các kiểm tra cài thực tế, registry, nguồn điện, đổi tên và cleanup trên các bản Windows khác nhau còn cần QA.
