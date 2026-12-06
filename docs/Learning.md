# Đọc dự án từ request đến SQL Server

| Khái niệm | File và cách dùng |
|---|---|
| MVC | `ScheduleController.Index` nhận ngày và bộ lọc, tạo `SchedulePage` rồi truyền cho `Views/Schedule/Index.cshtml`. Entity `ScheduleItem` chứa trạng thái nghiệp vụ, còn Razor tạo HTML. |
| Request lifecycle và routing | `Program.cs` cấu hình HTTPS, middleware lỗi, static assets, routing, authentication, rate limiting và authorization. URL `/schedule/details/42` khớp route `Details` và model binding chuyển 42 thành `int`. |
| DI và vòng đời | `Program.cs` đăng ký `PlannerDb`, `PlannerSchedules`, `AiSchedules` và `CurrentUser` theo scoped, dùng chung trong một request. `ReportFiles` và `TimeProvider` là singleton. Một đăng ký transient tạo instance mỗi lần resolve, phù hợp với đối tượng nhỏ không cần chia sẻ trạng thái. |
| EF Core và LINQ | `PlannerSchedules.Query` lọc chủ sở hữu trong `IQueryable`. Gọi `ToListAsync` chạy truy vấn. `AsNoTracking` dùng khi chỉ đọc. `SaveChangesAsync` phát lệnh SQL cho entity đang được theo dõi. |
| Repository và service | `PlannerSchedules` gom truy vấn lịch và invariant trong lúc ghi. `PlannerDb` đã cung cấp change tracking và transaction, nên không cần generic repository hay Unit of Work phụ. |
| DTO và ViewModel | `ScheduleInput` chỉ gồm dữ liệu được phép sửa. `EditPage` kết hợp input với danh sách danh mục dùng cho Razor. `UserId` lấy từ `CurrentUser` và không có trong request chỉnh lịch. |
| Quan hệ SQL | `PlannerDb.OnModelCreating` tạo khóa kép `(UserId, CategoryId)` để lịch tham chiếu đúng danh mục cùng chủ. `GoalScheduleItems` nối mục tiêu với công việc. `StudySessions` dùng PK đồng thời làm FK tới lịch. |
| Xác thực và phân quyền | `Accounts` xác thực bằng ASP.NET Core Identity và password hasher. `[Authorize]` chặn phiên chưa xác thực. Policy `ManageSystem` kiểm tra role Admin. Truy vấn trong service kiểm tra quyền sở hữu thực thể. |
| Claims, Role và cookie | Cookie mang principal Identity, có HttpOnly, Secure và SameSite. `CurrentUser.Id` lấy claim định danh. Role User được gán khi đăng ký. `Admin/OverviewController` kiểm tra mật khẩu quản trị trước khi đổi role. |
| JWT, access token và refresh token | `JwtSessions.BuildAsync` tạo JWT với header, payload gồm claims và chữ ký HS256. API validator kiểm tra issuer, audience, thuật toán, hạn và security stamp. `RotateAsync` chỉ lưu hash refresh token, đổi token trong transaction và khóa chuỗi khi gặp reuse. |
| CSRF | Form Tag Helper thêm antiforgery token vào POST. JavaScript đọc token từ meta và gửi trong header `X-CSRF-TOKEN`. Tất cả thao tác ghi dùng cookie có filter tương ứng. |
| XSS và SQL Injection | Razor encode dữ liệu theo ngữ cảnh. `SafeMarkdown` chặn HTML thô và hạn chế URL. Mã do AI tạo chỉ hiển thị dưới dạng văn bản. EF Core truyền tham số cho truy vấn; khóa ứng dụng dùng `ExecuteSqlInterpolatedAsync` để tham số hóa tên tài nguyên. |
| REST, HTTP status và ProblemDetails | `ScheduleApiController` trả 201 khi tạo, 204 khi xóa, 404 khi ID không thuộc tài khoản. `PlannerErrors` ánh xạ lỗi validate/xung đột thành ProblemDetails. |
| Fetch | `site.js` gửi thay đổi checklist qua POST. Máy chủ trả progress sau khi commit, rồi JS cập nhật progress bar. `calendar.js` hoàn tác drag khi backend từ chối. |
| HttpClient và JSON | `OpenAiProvider` lấy HTTP client từ factory, gửi JSON Schema và deserializes structured output. `AiDocuments` giới hạn kích thước, kiểm tra kiểu, thời điểm, danh mục và tài liệu. |
| Async/await | Controller gọi truy vấn bất đồng bộ với `CancellationToken`. Những đoạn dùng transaction như `AiSchedules.ConfirmAsync` await từng bước, giữ thứ tự ghi và tránh xác nhận trùng. |
| OOP và SOLID | `IAiProvider` cho phép `MockAiProvider` và `OpenAiProvider` đa hình. `AiDocuments` tập trung validation, `AiSchedules` điều phối quá trình. DI đưa implementation vào service, áp dụng Dependency Inversion. |
| Logging | ASP.NET Core ghi sự kiện ứng dụng. `AiSchedules` ghi ID lịch sử và mã lỗi. `AuditEvents` lưu hoạt động tài khoản. Không bật sensitive data logging trong EF. |
| Unit và integration test | `ScheduleAndAiTests` kiểm tra quy tắc thuần và mock HTTP. `WebFlows` gọi endpoint với TestServer qua SQL thật, kiểm tra token và quyền sở hữu. |
| Git | `git status --short` xem file mới/chỉnh sửa. `git diff` xem phần sửa sau khi đã track. Không đưa User Secrets, database backup hoặc `artifacts/` vào commit. |

## Bài debug thực hành

1. Đặt breakpoint ở `ScheduleController.Edit`, sau đó POST một công việc từ Razor View. Xem `ModelState`, `Input.Start` và `Input.End`.
2. Step into `PlannerSchedules.SaveAsync`. Quan sát quá trình đổi giờ địa phương sang UTC, tìm danh mục theo chủ sở hữu và kiểm tra khoảng giao nhau.
3. Khi lịch trùng, xem status 409 ở browser Network hoặc gọi API qua Swagger. Khi lưu hợp lệ, tra hàng mới trong SSMS bằng UserId và StartsAt.
4. Đặt breakpoint ở `AiSchedules.ConfirmAsync`. Xác nhận hai lần từ hai request và theo dõi cùng một bản nháp trả kết quả idempotent.
5. Debug `WebFlows` trong Test Explorer để xem claim và refresh token rotation. Dùng giá trị token kiểm thử trong bộ nhớ, tránh copy vào log hoặc ảnh chụp.
