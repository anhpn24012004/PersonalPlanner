# Personal Planner V3

## Thay đổi và kiểm tra

| Giai đoạn | Mã nguồn | Kết quả kiểm tra |
| --- | --- | --- |
| Rà soát V2 | `PlannerDb.cs`, `PlannerSchedules.cs`, `Productivity.cs`, `NotificationController.cs` | Chức năng nhắc cũ chỉ truy vấn các mục có `ReminderAt` đến hạn. Bộ test V2 vẫn chạy sau nâng cấp. |
| Dự án và quỹ thời gian | `Projects.cs`, `TimeBudgets.cs`, `Productivity.cs`, `Views/Projects/` | Đã kiểm tra quyền sở hữu, mục tiêu liên kết, ưu tiên ngoại lệ ngày, tổng tuần và cộng giờ một lần cho một lịch đã liên kết trực tiếp lẫn qua dự án. |
| Lịch cố định | `WeeklyRoutines.cs`, `RoutinesController.cs`, `CalendarController.cs`, `calendar.js` | Đã kiểm tra lịch qua nửa đêm, hủy một lần xuất hiện và chặn bản nháp có mục đè lịch khóa, kể cả khi thay thế lịch. Chưa thao tác kéo thả trong Safari thật. |
| Thiết lập | `Onboarding.cs`, `Views/Onboarding/`, `AccountController.cs` | Đã kiểm tra tiếp tục phiên, chỉ lưu khi xác nhận và tài khoản cũ có lời mời. |
| Lập lịch và học bù | `PlanningAssistant.cs`, `PlanningContext.cs`, `AiSchedules.cs`, `Backlog.cs` | Đã kiểm tra giữ thời gian thực tế, học bù phần còn thiếu, chống xác nhận trùng, giữ liên kết và các luồng AI sẵn có với Mock. Gemini thật cần kiểm tra bằng cấu hình của môi trường đích. |
| Thông báo | `PlannerNotices.cs`, `NotificationDelivery.cs`, `NotificationController.cs`, `planner-push.js` | Đã kiểm tra phát sinh và cập nhật giờ nhắc, chống trùng, giờ yên lặng, cách ly tài khoản, SignalR qua WebSocket và giao thức Web Push với HTTP giả lập. Cần kiểm tra nhận push trên thiết bị thật. |
| Dashboard | `DashboardController.cs`, `Views/Dashboard/` | Các trang đã mở thành công trong bài kiểm thử MVC có dữ liệu V3. Edge headless kiểm tra wizard, tải lại, SignalR, chế độ tối và bố cục rộng 390 px. |
| Nâng cấp | `PersonalPlanningV3`, `PushDeliveryRecords`, `PersonalPlannerWeb.sql` | Đã nâng cấp database V2 thử nghiệm, chạy script hai lần và kiểm tra dữ liệu cũ. |

## Quan hệ dữ liệu

```mermaid
erDiagram
    USER ||--o| ONBOARDING_STATE : configures
    USER ||--o| PERSONAL_PREFERENCES : sets
    USER ||--o{ GOAL : owns
    USER ||--o{ PROJECT : owns
    GOAL ||--o{ GOAL_PROJECT : links
    PROJECT ||--o{ GOAL_PROJECT : contributes
    PROJECT ||--o| TIME_BUDGET : has
    TIME_BUDGET ||--o{ TIME_BUDGET_OVERRIDE : adjusts
    PROJECT ||--o{ MILESTONE : has
    PROJECT ||--o{ PROJECT_TASK : has
    MILESTONE o|--o{ PROJECT_TASK : groups
    PROJECT_TASK o|--o{ PROJECT_TASK : precedes
    PROJECT_TASK ||--o{ PROJECT_CHECK : tracks
    PROJECT_TASK o|--o{ SCHEDULE_ITEM : schedules
    PROJECT o|--o{ SCHEDULE_ITEM : schedules
    SCHEDULE_ITEM o|--o{ SCHEDULE_ITEM : carries
    USER ||--o{ WEEKLY_ROUTINE : owns
    WEEKLY_ROUTINE ||--o{ ROUTINE_EXCEPTION : adjusts
    USER ||--o{ NOTIFICATION : receives
    USER ||--o| NOTIFICATION_PREFERENCE : sets
    USER ||--o{ PUSH_SUBSCRIPTION : registers
    NOTIFICATION ||--o{ PUSH_DELIVERY : records
```

Quỹ theo ngày chọn ngoại lệ theo ngày cụ thể trước cấu hình của thứ. Thời gian thực tế dùng số phút lớn hơn giữa tổng Focus Timer và thời gian nhập tay cho cùng một công việc. Lịch cố định tính vào thời gian đã xếp. Thời gian thực tế cần có bản ghi thực hiện.

Trong dự án, **Đề xuất lộ trình bằng AI** tạo cột mốc dài hạn. **Đề xuất nhiệm vụ cho ngày này** tạo bản nháp theo ngày đã chọn, quỹ thời gian còn lại và cột mốc đang làm. Xác nhận bản nháp để thêm nhiệm vụ vào dự án. Nút **Xếp lịch** mở form chọn giờ vào ngày của nhiệm vụ.

## Publish lên Somee

### Chuẩn bị bộ publish

Tại thư mục chứa solution, chạy các lệnh sau để tạo bản Release dành cho IIS Application Pool 32 bit. Nếu panel báo 64 bit, dùng `win-x64` ở cả tùy chọn runtime lẫn tên thư mục đích. Bản framework-dependent dùng ASP.NET Core 10 trên máy chủ. Kiểm tra Somee đã cài runtime phù hợp với kiến trúc của pool. [Chế độ deploy ASP.NET Core trên Somee](https://somee.com/Doka/Help/Article/214/How_should_I_deploy_ASP.NET_Core_applications%3F_%28Deployment_Modes%29)

```powershell
dotnet publish PersonalPlanner.Web/PersonalPlanner.Web.csproj -c Release -r win-x86 --self-contained false -p:UseAppHost=false -o artifacts/somee-v3-release/web-win-x86
dotnet ef migrations script --idempotent --project PersonalPlanner.Infrastructure --configuration Release --output artifacts/somee-v3-release/PersonalPlanner-v3-upgrade.sql
```

### Cập nhật website đang chạy

1. Xác nhận đúng website và đúng database trên Somee. Lưu một bản của cấu hình production hiện tại ở máy cá nhân. Vào thư mục gốc của website và tạo `app_offline.htm` hoặc upload file bảo trì đã chuẩn bị. Đợi trang web hiện thông báo bảo trì để IIS giải phóng các DLL. [IIS và app_offline.htm](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/aspnet-core-module?view=aspnetcore-10.0)
2. Trong **MS SQL → Databases → database của website → Backup**, tạo bản sao lưu. Sau đó chọn **Run scripts → From your computer**, chọn `PersonalPlanner-v3-upgrade.sql` rồi bấm **Execute**. Script áp dụng các migration còn thiếu. Kiểm tra kết quả trước khi chuyển bước. [Chạy SQL trên Somee](https://www.somee.com/Doka/Help/Article/73/How_to_Run_SQL_Scripts)
3. Upload nội dung của thư mục publish vào ngay thư mục gốc của website. Các DLL, file `*.deps.json`, `*.runtimeconfig.json`, `wwwroot` và các thư mục đi kèm phải nằm đúng vị trí. Xem tab **Failed transfers** trong FileZilla và gửi lại các file lỗi.
4. Đối chiếu `web.config` đang dùng với bản publish. Với bản này, mục `aspNetCore` chạy `processPath="dotnet"`, `arguments=".\PersonalPlanner.Web.dll"` và `hostingModel="inprocess"`. Chuyển cấu hình production cũ sang cấu hình mới bằng trình quản lý HTTPS nếu cần rồi giữ `ASPNETCORE_ENVIRONMENT=Production`, `ConnectionStrings__DefaultConnection` và `Jwt__SigningKey` của website đang chạy. Đặt `Database__MigrateOnStartup=false` sau khi đã chạy script. Nếu production dùng `appsettings.Production.json`, giữ file đó trong thư mục gốc ứng dụng. [Publish ASP.NET Core lên IIS](https://learn.microsoft.com/en-us/aspnet/core/tutorials/publish-to-iis)
5. Gỡ `app_offline.htm` khi upload và migration đều xong. Mở website bằng HTTPS rồi thử đăng nhập, mở lịch, dự án, Focus Timer, thông báo và trang quản trị.

Đặt `Ai__Provider=Router` và cấu hình `Ai__Groq__ApiKey`, `Ai__Gemini__ApiKey`, `Ai__OpenRouter__ApiKey` cùng model tương ứng trong cấu hình production nếu cần dùng các dịch vụ này. Sau đó vào **Quản trị → Cài đặt AI** trên website vừa cập nhật để lưu thứ tự và thử JSON. Nếu giữ dịch vụ email, đặt `Mail__PublicOrigin` theo URL HTTPS của website. Dữ liệu tài khoản và vai trò tiếp tục lấy từ database Somee đã nâng cấp.

### Lịch sử đăng nhập

Migration `LoginSessionMetadata` bổ sung thiết bị và quốc gia ước tính cho các lần đăng nhập thành công. Phiên cũ vẫn giữ thời điểm đăng nhập. Dữ liệu [DB-IP Country Lite](../PersonalPlanner.Web/Data/README.md) nằm trong bản publish nên việc tra cứu thực hiện tại máy chủ.

Nếu website chạy qua proxy, địa chỉ kết nối phải là IP người dùng do IIS hoặc proxy tin cậy chuyển tiếp. Website đọc `HttpContext.Connection.RemoteIpAddress`. [Cấu hình proxy tin cậy cho ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

### Web Push và worker

Tạo một cặp khóa VAPID trên máy quản trị. Có thể dùng `npx web-push generate-vapid-keys`. Cấu hình `Push__PublicKey`, `Push__PrivateKey` và `Push__Subject` trên server. Subject dùng email liên hệ dạng `mailto:`. Giữ khóa riêng trong cấu hình máy chủ. Dùng cùng bộ khóa khi chạy web và worker.

Website cần HTTPS. Đăng nhập, mở **Thông báo → Bật trên thiết bị này** rồi bấm **Gửi thử**. Phản hồi thành công xác nhận dịch vụ Push đã nhận yêu cầu. Sau đó kiểm tra khay hệ điều hành để xác nhận thiết bị đã nhận. [Push API](https://developer.mozilla.org/en-US/docs/Web/API/Push_API)

Somee có tùy chọn **Allow Always On** theo hosting package. Kiểm tra trong bảng quản trị của gói đang dùng. Khi IIS ngừng process do idle, SQL giữ các thông báo và trạng thái đã ghi. Website đang mở tiếp tục dùng cơ chế tải lại thông báo định kỳ nếu WebSocket gián đoạn. [Somee Allow Always On](https://somee.com/DOKA/Shop/AttributeDetails?atid=14160) · [IIS Application Initialization và Idle Timeout](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/advanced)

Nếu gói thiếu Always On, chạy cùng bản publish trên máy riêng có tiến trình chạy liên tục và có thể kết nối SQL đích. Dùng service manager để tự khởi động lại. Đặt `ASPNETCORE_URLS=http://127.0.0.1:9080`, `Notifications__RunWorker=true`, cùng connection string và VAPID. Đặt `Notifications__RunWorker=false` ở web Somee để chỉ máy riêng chạy worker. Web Somee vẫn nạp thông báo SQL khi trình duyệt làm mới danh sách. SignalR của bản này phát trong cùng tiến trình, nên worker riêng được phản ánh vào chuông qua polling.
