# Personal Planner & AI Study Manager

Web app quản lý lịch cá nhân, ca học và mục tiêu bằng ASP.NET Core MVC, .NET 10 và SQL Server. Website dùng Razor Views, Bootstrap 5, FullCalendar, Chart.js, SweetAlert2 và Highlight.js. Trình duyệt đăng nhập bằng cookie Identity. API dùng JWT và refresh token xoay vòng.

## Chạy trên Windows

Cần .NET 10 SDK và SQL Server có tài khoản Windows được cấp quyền cho database ứng dụng. Mở solution bằng Visual Studio với workload ASP.NET and web development, hoặc chạy PowerShell tại gốc dự án.

```powershell
dotnet dev-certs https --trust
dotnet restore
dotnet run --project PersonalPlanner.Web --launch-profile https
```

Mở [https://localhost:7016](https://localhost:7016). Đăng ký tài khoản, đăng nhập, chọn **Thử lịch mẫu 07/12** và **Xác nhận lưu lịch**. Lịch mẫu có 22 công việc, 540 phút học và một ca ngủ qua nửa đêm. Tài khoản mới chỉ nhận danh mục mặc định. Tại [API Docs](https://localhost:7016/api-docs), dùng `POST /api/auth/login` rồi nhập access token vào **Authorize**.

Trong Visual Studio 2026, mở `PersonalPlanner.sln`, chọn **Personal Planner Web** trên thanh chạy rồi nhấn **F5**. Bạn cũng có thể nhấp chuột phải vào **PersonalPlanner.Web**, chọn **Set as Startup Project** rồi dùng profile **https**.

Development mặc định dùng SQL Server instance `.` và database `PersonalPlannerWeb`, xác thực Windows và tự chạy migration. Đổi kết nối nếu dùng một instance khác.

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=PersonalPlannerWeb;Integrated Security=True;TrustServerCertificate=True" --project PersonalPlanner.Web
```

## AI, quản trị và email

Mục **AI tạo lịch** mở trợ lý hội thoại. Chọn ngày và hoạt động, rồi xem tổng hợp để tạo bản nháp. Câu trả lời đã gửi được lưu theo tài khoản. Bạn có thể dùng lại kế hoạch ngày trước, áp dụng gợi ý học tập, chỉnh bản nháp trên timeline và xác nhận để lưu vào lịch. **Chế độ nâng cao** mở trình nhập prompt, lịch sử và các bản nháp. **Nhập JSON** vẫn có lối vào riêng.

- **AI mô phỏng** là cấu hình mặc định. Trang AI hiển thị rõ chế độ và dùng lịch mẫu. Chức năng nhập JSON hoạt động độc lập với nhà cung cấp.
- **Gemini** dùng Gemini Developer API để trả lịch theo JSON Schema của ứng dụng. Trong Visual Studio, nhấp chuột phải vào `PersonalPlanner.Web`, chọn **Manage User Secrets**, rồi thêm mục `Ai` bên dưới vào JSON hiện có. Tạo key trong [Google AI Studio](https://aistudio.google.com/apikey).
- **OpenAI** dùng Responses API với Structured Outputs. Cấu hình `Ai:Provider=OpenAI`, `Ai:Model` và `Ai:ApiKey` qua User Secrets. Chọn model trong tài khoản của bạn có hỗ trợ Structured Outputs. Tùy chọn gửi lịch đã có chỉ chuyển các khoảng giờ bận khi được bật. Prompt được giữ 90 ngày mặc định và có thể xóa khỏi lịch sử.
- **Admin** đầu tiên được tạo khi khởi động với cả ba giá trị `BootstrapAdmin:Username`, `BootstrapAdmin:Email` và `BootstrapAdmin:Password`. Dùng User Secrets trên máy phát triển rồi bỏ password bootstrap khỏi cấu hình sau khi tài khoản được tạo.
- **Email** cần `Mail:Host`, `Mail:Port`, `Mail:From`, `Mail:PublicOrigin` (HTTPS) và tài khoản SMTP `Mail:Username` / `Mail:Password` nếu máy chủ yêu cầu. SMTP dùng TLS. Màn hình xác thực và khôi phục mật khẩu báo rõ khi dịch vụ chưa cấu hình.

```json
{
  "Ai": {
    "Provider": "Gemini",
    "Model": "gemini-3.5-flash-lite",
    "ApiKey": "<API key từ Google AI Studio>"
  }
}
```

Giữ mục `Mail` và các mục đã có trong User Secrets. Sau khi lưu, khởi động lại web rồi mở **AI tạo lịch**. Trợ lý sẽ gọi Gemini khi bạn chọn **Tạo lịch trình** trên màn hình tổng hợp. Tùy chọn dùng gợi ý cá nhân và giữ các khung giờ bận quyết định có gửi thêm ngữ cảnh đó khi tạo lịch hay không. [Tài liệu model](https://aistudio.google.com/docs/models/gemini-3.5-flash-lite)

Các lệnh dưới đây là ví dụ cấu hình **OpenAI** và signing key JWT cục bộ.

```powershell
dotnet user-secrets set "Ai:Provider" "OpenAI" --project PersonalPlanner.Web
dotnet user-secrets set "Ai:Model" "<model-ho-tro-structured-outputs>" --project PersonalPlanner.Web
dotnet user-secrets set "Ai:ApiKey" "<api-key>" --project PersonalPlanner.Web
$bytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$rng.Dispose()
$jwtKey = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:SigningKey" $jwtKey --project PersonalPlanner.Web
```

Development khi thiếu khóa JWT dùng khóa ngẫu nhiên trong bộ nhớ. Access token do lần chạy trước phát hành hết hiệu lực ngay khi khởi động lại trong chế độ đó.

## Database và kiểm thử

```powershell
dotnet build
dotnet test
dotnet tool restore
dotnet ef migrations list --project PersonalPlanner.Infrastructure
dotnet ef database update --project PersonalPlanner.Infrastructure
```

CLI migration đọc `ConnectionStrings__DefaultConnection` nếu được đặt. Nếu dùng instance riêng, đặt cùng connection string ở biến môi trường trước khi chạy `dotnet ef`. Khi mở script [PersonalPlannerWeb.sql](docs/PersonalPlannerWeb.sql) trong SSMS, chọn hoặc tạo database ứng dụng trước khi chạy. Script idempotent dựa trên `__EFMigrationsHistory`. Dùng Object Explorer để xem khóa và index ở các bảng `ScheduleItems`, `RefreshTokens`, `AiDrafts` và `ChecklistItems`.

Xem [hướng dẫn Version 3](docs/Version3.md) để nâng cấp dữ liệu trên Somee, cấu hình Web Push và chạy worker riêng.

Các integration test dùng `WebApplicationFactory` và SQL Server, tạo database tên `PersonalPlannerTest_<GUID>` rồi dọn sau khi chạy. SQL Server mặc định là instance `.`. Đặt `PERSONALPLANNER_TEST_SQL` để dùng máy chủ khác. Chỉ chạy test nghiệp vụ với `dotnet test --filter FullyQualifiedName~UnitTests`.

## Đóng gói và IIS

```powershell
dotnet publish PersonalPlanner.Web -c Release -o artifacts/publish
```

Trên Windows Server, cài .NET 10 Hosting Bundle. Tạo IIS site trỏ vào thư mục publish, cấu hình HTTPS binding và dùng Application Pool riêng. Thiết lập `ConnectionStrings__DefaultConnection`, `Jwt__SigningKey` và cấu hình AI/SMTP cần dùng bằng biến môi trường hoặc dịch vụ quản lý secret. Cấp quyền cho tài khoản dịch vụ IIS trên SQL Server. Chạy migration từ môi trường có quyền thay đổi schema trước khi bật application pool. Khi triển khai nhiều instance, cấu hình cùng signing key, cùng kho Data Protection keys bảo vệ bằng chứng chỉ, và đặt tên ứng dụng nhất quán cho cookie. Các giới hạn tần suất cố định ở middleware áp dụng theo instance. Hạn mức AI theo tài khoản được ghi và khóa bằng SQL Server.

JWT nội bộ phù hợp để học, dùng công cụ API và tích hợp trong phạm vi sản phẩm. Khi một hệ thống cần OAuth 2.0/OpenID Connect, cấp quyền theo scope hoặc đăng nhập liên ứng dụng, dùng Identity Provider đáp ứng các giao thức này. Logout phiên thường thu hồi refresh token. Access token đang dùng có thể còn hiệu lực tối đa 15 phút. Logout toàn bộ, đổi mật khẩu, khóa người dùng và đổi vai trò cập nhật security stamp để từ chối cả access token đã phát hành.

## Tài liệu

- [Kiến trúc, Use Case, ERD và sơ đồ luồng](docs/Architecture.md)
- [Giải thích kỹ thuật theo từng file](docs/Learning.md)
- [Triển khai, kiểm thử và phạm vi còn lại](docs/Implementation.md)
- [JSON Schema](PersonalPlanner.Infrastructure/AIProviders/schedule.schema.json)
- [SQL migration script](docs/PersonalPlannerWeb.sql)
