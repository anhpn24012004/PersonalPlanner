# Tiến trình triển khai

| Phase | Source chính | Luồng kiểm tra |
|---|---|---|
| 1 · Nền tảng | `PersonalPlanner.sln`, `Program.cs`, `PlannerDb.cs`, `Architecture.md`, migrations và script SSMS | Restore, build, xác nhận schema và role |
| 2 · Tài khoản | `Identity/Accounts.cs`, `Authentication/JwtSessions.cs`, `AccountController`, `ProfileController`, `AuthApiController` | Đăng ký, cookie, JWT, thu hồi và cách ly role |
| 3 · Lịch và ca học | `PlannerSchedules.cs`, `StudyContent.cs`, `ScheduleController`, `StudyController`, `CalendarController` | CRUD, checklist, lịch qua ngày, cảnh báo trùng, chủ đề và tệp |
| 4 · AI | `AiDocuments.cs`, `AiProviders.cs`, `AiSchedules.cs`, `SampleSchedule.cs`, `Views/AiSchedule` | Import, Mock, preview, sửa, kiểm tra lại và xác nhận idempotent |
| 5 · Dashboard | `DashboardController`, `Views/Dashboard`, `charts.js`, `calendar.js`, `site.css` | Đổi ngày, KPI thật, Chart.js, lịch và giao diện mobile |
| 6 · Productivity | `Productivity.cs`, `FocusController`, `GoalController`, `JournalController`, `NotificationController` | Phiên qua reload, mục tiêu từ công việc, nhật ký, nhắc việc, mẫu lịch |
| 7 · Admin và báo cáo | `Areas/Admin`, `AnalyticsController`, `ReportFiles.cs` | Vai trò, khóa tài khoản, danh mục mặc định, quota và xuất tệp |
| 8 · Kiểm thử và đóng gói | `PersonalPlanner.Tests`, `README.md`, `Learning.md` | Build, test SQL thực, thử Edge, publish Release cho IIS |

## Kiểm tra đã thực hiện

- Build Release và publish từ solution .NET 10. Kiểm tra model EF khớp với migration đã tạo.
- Chạy 16 test xUnit, gồm JWT sai chữ ký/hết hạn, quay vòng và reuse refresh token, kiểm tra quyền sở hữu, checklist, focus, tải tệp và xác nhận AI đồng thời.
- Kiểm tra Edge với SQL Server riêng cho đăng ký/đăng nhập, lịch mẫu, panel chi tiết, FullCalendar, đổi theme, giao diện mobile, AI Mock, focus qua reload, mục tiêu, nhật ký, xuất Excel/CSV/PDF/JSON.

## Quyết định và giới hạn

- Frontend Razor gọi các endpoint cùng origin được bảo vệ bằng cookie và CSRF. API Bearer dành cho client ngoài. Mỗi bên dùng cùng service xử lý nghiệp vụ.
- Dữ liệu lịch đi vào SQL theo UTC. Giờ hiển thị theo múi giờ hồ sơ. Lịch lặp tạo trước các lần thực hiện tối đa một năm khi lưu, mặc định 90 ngày. Một lần thực hiện sửa và xóa riêng.
- Chế độ thay thế chỉ tác động công việc bắt đầu trong ngày của bản nháp. Công việc bắt đầu từ ngày trước và kéo sang ngày đang lập lịch vẫn được giữ, xung đột sẽ được báo.
- Tệp học tập giới hạn PDF, TXT và Markdown tối đa 2 MB và tải xuống dưới dạng attachment. Nội dung Markdown và chương trình ví dụ do người dùng hoặc AI gửi chỉ dùng để hiển thị.
- OpenAI và SMTP cần cấu hình thật mới có thể xác nhận gọi dịch vụ. Kiểm thử nhà cung cấp chạy bằng Mock và HTTP handler kiểm thử cho lỗi 429, timeout và thiếu key.
- PDF dùng phông Segoe UI của Windows. IIS là đích đóng gói được hướng dẫn, cần cấu hình HTTPS và kết nối SQL trên máy chủ triển khai.
- Đồng hồ làm việc lưu trên SQL để phục hồi khi reload. Bộ đếm nghỉ lưu trong session của tab. Thông báo trình duyệt cần có quyền và tab ứng dụng. Nhắc lịch hiển thị trong website.
- Bộ lọc báo cáo hỗ trợ khoảng tối đa 366 ngày. Kỳ tùy chỉnh dài hơn có thể chia theo năm.
- API CRUD nhận giờ địa phương dạng `2026-12-07T08:00:00` theo múi giờ hồ sơ. Bản nháp nhập/xuất JSON chứa UTC offset rõ ràng, ví dụ `2026-12-07T08:00:00+07:00`.
