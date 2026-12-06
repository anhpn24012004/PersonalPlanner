# Personal Planner & AI Study Manager

## Use cases

| Vai trò | Nghiệp vụ |
|---|---|
| Khách | Đăng ký, đăng nhập, yêu cầu liên kết khôi phục |
| User | Quản lý lịch và ca học, xem lịch, dùng Focus Timer, đặt mục tiêu và ghi nhật ký |
| User | Tạo hoặc nhập bản nháp, chỉnh sửa, kiểm tra xung đột, xác nhận lưu |
| Admin | Quản lý trạng thái tài khoản, mặc định hệ thống và tổng lượt AI |

## Kiến trúc

```mermaid
flowchart LR
    Browser --> Razor["Web · MVC và Razor"]
    ApiClient --> API["Web · JWT API"]
    Razor --> App["Application · DTO và quy tắc"]
    API --> App
    App --> Domain
    Infra["Infrastructure · EF, Identity và HTTP"] --> App
    Razor --> Infra
    API --> Infra
    Infra --> SQL[(SQL Server)]
    Infra --> AI["OpenAI hoặc Mock"]
```

Browser dùng cookie Identity có CSRF token khi ghi dữ liệu qua MVC. API dùng `Authorization: Bearer`. MVC gọi cùng service với API, nên trình duyệt không cần giữ refresh token. `Domain` chứa entity. `Application` chứa validation và cấu trúc AI. `Infrastructure` chứa lưu trữ, xác thực và kết nối ngoài. `Web` cấu hình DI và chứa endpoint, view, CSS, JavaScript. `Tests` kiểm tra nghiệp vụ và luồng HTTP/SQL.

## ERD

```mermaid
erDiagram
    AspNetUsers ||--o{ RefreshTokens : owns
    AspNetUsers ||--o{ Categories : owns
    AspNetUsers ||--o{ ScheduleItems : owns
    AspNetUsers ||--o{ AiDrafts : owns
    AspNetUsers ||--o{ AiHistory : owns
    AspNetUsers ||--o{ FocusSessions : owns
    AspNetUsers ||--o{ Goals : owns
    AspNetUsers ||--o{ DailyReviews : owns
    AspNetUsers ||--o{ ScheduleTemplates : owns
    ScheduleTemplates ||--o{ ScheduleTemplateItems : snapshots
    Categories ||--o{ ScheduleItems : categorizes
    ScheduleItems ||--o| StudySessions : details
    ScheduleItems ||--o{ ChecklistItems : contains
    ScheduleItems ||--o{ LearningResources : references
    ScheduleItems ||--o{ Attachments : stores
    ScheduleItems ||--o{ GoalScheduleItems : contributes
    Goals ||--o{ GoalScheduleItems : links
    Goals ||--o{ GoalMilestones : has
    DailyReviews ||--o{ SubjectReviews : has
```

Một danh mục loại Study đại diện một môn học. Các khóa danh mục và lịch có cặp `(UserId, Id)` dùng cho quan hệ cần ràng buộc sở hữu ở SQL. Khoảng UTC dùng cận phải mở. Diễn giải ngày và giờ theo Asia/Ho_Chi_Minh mặc định. Chi tiết về constraint, nullable và cascade có trong migration và script SQL.

| Nhóm bảng | Khóa, ràng buộc và chỉ mục |
|---|---|
| Identity và refresh | Email và username chuẩn hóa có unique index. Refresh token dùng PK GUID, FK UserId, SHA-256 unique và index `(UserId, TokenFamilyId)`. Thời điểm thu hồi và ID token thay thế nullable. |
| Danh mục và lịch | Tên danh mục unique theo UserId. FK danh mục dùng khóa đồng sở hữu. Index lịch theo UserId và thời gian. Check giờ kết thúc sau giờ bắt đầu, phút thực tế không âm. Ngày lặp và giờ nhắc tùy chọn. Unique index lần lặp dùng ID series và ngày thực hiện. |
| Ca học và tệp | PK ca học cũng là FK lịch. Checklist có FK lịch và tùy chọn FK cha để biểu diễn bài tập dưới chủ đề. Tệp có FK lịch và check dung lượng. Ca học, checklist, tài liệu và tệp xóa cùng lịch khi xóa vật lý. |
| Mục tiêu và nhật ký | Mục tiêu nối lịch bằng bảng liên kết có PK kép. Nhật ký unique theo `(UserId, Day)`. Điểm môn có PK kép và check trong khoảng 0–10. Những liên kết chéo dùng cổng nghiệp vụ xác thực chủ sở hữu trong transaction. |
| Focus và AI | Focus có filtered unique index cho một phiên đang mở trên mỗi tài khoản. Draft và Focus có rowversion. AI history và draft có index theo chủ và thời điểm. Ngày xác nhận nullable. |
| Cài đặt | SystemOptions là hàng cấu hình hệ thống có ID cố định. CategoryPresets có tên unique và được sao chép khi tạo tài khoản. Múi giờ, ảnh, theme và nút bật/tắt nhắc việc lưu ở hồ sơ Identity. |

Các bảng chính dùng FK đến tài khoản với chính sách NoAction. Khi xóa tài khoản, service xác minh mật khẩu rồi xóa liên kết và dữ liệu thuộc tài khoản trong transaction theo thứ tự FK. Bản nháp, mẫu lịch và prompt cần giữ ảnh chụp JSON của nguồn nên lưu payload dài bằng NVARCHAR.

## Xác thực API

```mermaid
sequenceDiagram
    Client->>API: POST /api/auth/login
    API->>Identity: Kiểm tra mật khẩu và lockout
    API->>SQL: Lưu hash refresh token và family
    API-->>Client: JWT 15 phút và refresh token
    Client->>API: Authorization Bearer
    API->>API: Kiểm tra chữ ký HS256, issuer, audience, hạn và tài khoản
    Client->>API: POST /api/auth/refresh
    API->>SQL: Khóa family, thu hồi token cũ và tạo token mới
    Note over API,SQL: Token cũ bị dùng lại sẽ thu hồi cả family
```

## Tạo lịch bằng AI

```mermaid
flowchart TD
    Prompt["Prompt + ràng buộc"] --> Quota["Xác thực, kiểm tra quota"]
    Quota --> Provider["Provider HTTP hoặc Mock"]
    Provider --> Validate["Parse JSON và kiểm tra lịch"]
    Import["Dán hoặc tải JSON"] --> Validate
    Validate --> Draft["Bản nháp riêng của người dùng"]
    Draft --> Preview["Xem trước, chỉnh sửa"]
    Preview --> Confirm["Xác nhận và kiểm tra lại trong transaction"]
    Confirm --> Schedule["Lịch chính thức trong SQL Server"]
```

## Wireframe

```text
┌─────────────────┬─────────────────────────────────────────────────┐
│ Planner         │ Ngày · giờ       Tìm      + Công việc    Tài khoản│
│ Tổng quan       ├─────────────────────────────────────────────────┤
│ Lịch / Công việc│ Tiêu đề trang                   Hành động chính │
│ AI tạo lịch     │ KPI                                             │
│ Học tập         │ Timeline / Bản nháp              Biểu đồ        │
│ Mục tiêu        │ Chi tiết ca học                   Mục tiêu      │
│ Nhật ký         │                                                  │
└─────────────────┴─────────────────────────────────────────────────┘
```

Trình tự kiểm tra là nền tảng và SQL, xác thực, Planner, AI, Dashboard/Calendar, Productivity, Admin/báo cáo, kiểm thử và đóng gói.
