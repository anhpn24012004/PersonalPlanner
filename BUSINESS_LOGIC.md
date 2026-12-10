# Nghiệp vụ Personal Planner

## Audit trước thay đổi

| Luồng | Hiện trạng phát hiện |
|---|---|
| Dự án → lịch | `ScheduleItem.ProjectTaskId` chỉ chứa một nhiệm vụ. AI và import từng liên kết dựa trên tên. Chỉnh ca, sao chép và xếp bù ghi trực tiếp vào lịch. |
| Checklist | `ProjectCheck` và `ChecklistItem` được cập nhật riêng nên checklist trong ca không phản ánh checklist dự án. |
| Thời gian | `ScheduleItem.ActualMinutes` là số phút dùng chung của ca. Focus Timer và số phút nhập tay được hợp nhất bằng giá trị lớn hơn. Quỹ và báo cáo đã đọc tổng phút của ca này. |
| Tiến độ | Dự án, cột mốc, mục tiêu và dashboard đếm ở các cấp khác nhau. Mục tiêu đếm ca hoàn thành có thể ghi nhận thêm việc chỉ vì một ca kết thúc. |
| AI | Hội thoại dựng prompt dài, gọi một provider để sinh toàn bộ lịch và nội dung. Lịch cố định được soát lại khi xác nhận nhưng Gemini vẫn nằm trên đường xử lý tạo lịch. |
| Tồn đọng | Lịch bù giữ `CarryOverFromId`, song phân bổ dựa chủ yếu vào ca quá hạn và chưa đọc nhiều nhiệm vụ cùng ca. |
| Thông báo | SQL lưu sự kiện để chống trùng, SignalR cập nhật chuông và Web Push kiểm tra lại thời điểm trước khi gửi. |

## Thiết kế chuẩn hóa

`Goal → GoalProject → Project → Milestone → ProjectTask → ProjectCheck`. `ScheduleTask` nối ca với nhiệm vụ cùng dự án. Checklist nhiệm vụ được đọc và cập nhật trực tiếp trên `ProjectCheck`. Checklist riêng của ca tiếp tục dùng `ChecklistItem`.

Tiến độ nội dung dùng dữ liệu nhiệm vụ và checklist. Tiến độ thời gian dùng số phút của ca, phân bổ cho các nhiệm vụ theo số phút dự kiến và thứ tự trong ca. Mục tiêu theo thời gian đếm một lần mỗi ca. Hoàn thành ca và hoàn thành nhiệm vụ là hai thao tác riêng.

Migration sao chép liên kết có khóa ngoại rõ ràng vào bảng mới. Các ca cũ chưa có khóa ngoại được giữ nguyên, người dùng có thể thêm liên kết từ chi tiết ca. Không suy diễn danh tính nhiệm vụ từ tên.

## Nghiệp vụ sau thay đổi

- Mỗi ca có thể thực hiện nhiều nhiệm vụ cùng dự án. Mỗi nhiệm vụ có thể xuất hiện trong nhiều ca. Số phút thực tế được phân bổ theo trọng số phút dự kiến. Phần lẻ được chia theo thứ tự phân bổ để tổng luôn khớp với số phút thực tế của ca.
- Các ca đọc cùng checklist của dự án. Bỏ đánh dấu một mục ở nhiệm vụ đã hoàn thành sẽ mở lại nhiệm vụ và cột mốc. Kết thúc ca cập nhật thời gian. Mục tiêu đếm nhiệm vụ hoàn thành dựa vào trạng thái nhiệm vụ gốc và chỉ tính mỗi nhiệm vụ một lần.
- Màn hình AI tạo lịch có luồng xếp lịch dự án. C# lấy nhiệm vụ đủ điều kiện của tài khoản, trừ lịch đã có và lịch cố định, áp dụng giới hạn ngày, dùng quỹ tối thiểu và mục tiêu tuần để ưu tiên. Bộ lập lịch chia ca tối đa 60 phút và chừa thời gian nghỉ. Lịch hẹn người dùng khai trong hội thoại và giờ sinh hoạt có thời điểm được giữ chỗ. Khi cần, một yêu cầu Groq chỉ gợi ý thứ tự giữa các nhiệm vụ đồng hạng từ danh sách ID giới hạn do máy chủ chọn.
- Bản nháp lưu ID nhiệm vụ phía máy chủ. Người dùng có thể dời giờ ca trong khung cho phép và phải xác nhận trước khi lưu. Máy chủ kiểm tra lại quyền sở hữu, thời lượng, quỹ ngày, lịch trùng và giờ cố định. Prompt nâng cao, Import JSON và đề xuất nhiệm vụ theo ngày tiếp tục có đường riêng.
- Chi tiết ca học có nút tạo lý thuyết, ví dụ và bài tập. Kết quả lưu theo ca và được dùng lại khi mở trang. Các bài tập do AI viết được trình bày trong phần ôn tập, còn checklist tiến độ dùng dữ liệu dự án.
- Tồn đọng mang nhiệm vụ gốc và số phút còn thiếu sang ca bù. Luồng bù khóa theo tài khoản và đánh dấu ca gốc đã dời khi tạo nhiều ca. Thay đổi ca hủy nhắc chưa đọc. Web Push kiểm tra lại trạng thái trước khi gửi.

## Triển khai local theo giai đoạn

| Giai đoạn | Tệp và kiểm tra |
|---|---|
| Audit | Đọc luồng lịch, dự án, mục tiêu, thời gian, AI, migration và thông báo. Chạy 39 test nền. |
| Quan hệ và tiến độ | `Schedule.cs`, `PersonalPlanning.cs`, `Tracking.cs`, `PlannerDb.PersonalPlanning.cs`, `ProgressRules.cs`, `ProgressTracking.cs`, `PlannerSchedules.cs`, `Projects.cs`, `Productivity.cs`. Kiểm thử nhiều ca, nhiều nhiệm vụ, checklist dùng chung, quyền sở hữu và tổng phút. |
| Lập lịch | `DailyScheduling.cs`, `AiSchedules.cs`, `PlanningAssistant.cs`, `PlanningContext.cs`. Kiểm thử giới hạn thời gian, phụ thuộc, xác nhận lặp và lịch cố định. Log ghi thời gian truy vấn, AI xếp ưu tiên, lập lịch, validate và lưu bản nháp. |
| AI | `AIProviders`, `AiTaskPriorities.cs`, `AiSettingsController.cs`, `Views/AiSettings/Index.cshtml`, `Program.cs`. Test HTTP mô phỏng Groq thành công, 429 có Retry-After, 503, lỗi xác thực, JSON lỗi và fallback miễn phí. |
| Giao diện và học bù | `ScheduleController.cs`, `ProjectsController.cs`, `DashboardController.cs`, views lịch, dự án và AI, `draft.js`, `Backlog.cs`, `PlannerNotices.cs`, `NotificationDelivery.cs`. Kiểm thử xác nhận thời lượng bù, giữ nhiệm vụ gốc và tái sử dụng nội dung AI đã lưu. |
| Dữ liệu | Migration `ScheduleTaskAssignments`, `AiRoutingPolicy` và `CachedStudyMaterial`. Test chạy script idempotent hai lần trên SQL Server test, gồm ca cũ đã có khóa và ca cần người dùng xác nhận liên kết. |

## Cấu hình AI và giới hạn kiểm chứng

`Ai:Provider=Router` mặc định. Thứ tự mặc định là Groq, Gemini, OpenRouter rồi OpenAI nếu được bật và có hạn mức. Đặt khóa trong User Secrets hoặc biến môi trường tương ứng với `Ai:Groq:ApiKey`, `Ai:Gemini:ApiKey`, `Ai:OpenRouter:ApiKey` và `Ai:OpenAI:ApiKey`. Tên model có thể cấu hình ở cùng nhóm hoặc trong Quản trị → Cài đặt AI. Đối với Gemini và Groq dùng khóa của gói có thanh toán, đặt `Paid=true` cho nhà cung cấp đó để áp dụng chính sách trả phí. OpenRouter nhận diện tuyến miễn phí theo `:free` hoặc `openrouter/free`.

Trang quản trị giới hạn lượt gọi trả phí mỗi ngày (UTC) và token đầu ra. Số liệu theo từng lần gọi của router được giữ trong bộ nhớ đến khi ứng dụng khởi động lại. Lịch sử dùng AI tiếp tục lưu trong SQL Server. Quản trị có thể thử kết nối và thử schema với khóa của môi trường local.

Các bài test dùng SQL Server test và phản hồi HTTP mô phỏng. Chưa kiểm tra khóa API thật, thời gian phản hồi trên hosting và nhận Web Push trên thiết bị thật. Dữ liệu Somee và gói publish giữ ở trạng thái trước thay đổi.
