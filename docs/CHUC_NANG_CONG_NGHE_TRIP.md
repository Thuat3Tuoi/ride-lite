# Trip Service — Chức năng và công nghệ

Trip sở hữu hồ sơ Rider, thông tin chuyến, cước đã xác nhận và lịch sử xử lý bồi hoàn của chuyến. Khi Rider đặt xe, Trip hỏi MatchingPricing để lấy giá. Khi tài xế trả khách, Trip yêu cầu Payment thu đúng cước đã chốt.

## Chức năng

Các đường dẫn dưới đây dùng tiền tố công khai `/api` của Gateway.

| Chức năng | Cách xử lý | API tiêu biểu |
|---|---|---|
| Quản lý Rider | Operator tạo và liệt kê hồ sơ. Việc đọc, cập nhật hồ sơ chịu kiểm tra quyền của người gọi. | `POST /api/riders`, `GET /api/riders`, `GET` và `PUT /api/riders/{id}` |
| Xem giá và đặt chuyến | Rider có thể xem giá trước khi tạo chuyến. Khi đặt xe, Trip lưu chuyến ở trạng thái `REQUESTED`, lấy giá từ MatchingPricing và hỗ trợ tự xác nhận nếu giá phù hợp với kỳ vọng đã gửi. | `POST /api/trip-quotes`, `POST /api/trips` |
| Xác nhận giá và tìm tài xế | Rider lấy lại giá trên cùng chuyến nếu bước báo giá bị gián đoạn. Xác nhận giá bắt đầu điều phối, từ chối giá sẽ hủy chuyến. Trip ghi nhận tài xế nhận chuyến hoặc kết quả hết ứng viên. | `POST /api/trips/{id}/retry-quote`, `confirm-quote`, `reject-quote` |
| Theo dõi hành trình | Xem danh sách hoặc chi tiết chuyến theo quyền. Tài xế báo đã đến điểm đón, bắt đầu chuyến và trả khách. Khi hủy hoặc trả khách, Trip lưu yêu cầu giải phóng tài xế nếu đã có người nhận chuyến. | `GET /api/trips/{id}`, các thao tác `driver-arrived`, `start`, `dropoff`, `cancel` |
| Yêu cầu thu tiền và đóng chuyến | Trip tra phương thức khả dụng từ Payment, phát `trip.payment-requested` và theo dõi lần mở checkout. Khi Payment xác nhận đã thu đúng cước, Trip cập nhật kết quả và đóng chuyến đủ điều kiện. | `GET /api/trips/{id}/payment-retry`, `POST /api/trips/{id}/retry-payment` |
| Bồi hoàn | Nếu khoản thu hợp lệ đến sau khi chuyến đã hủy hoặc hết tài xế và Trip chưa ghi nhận thanh toán, Trip mở hồ sơ, yêu cầu Payment hoàn tiền và nhận kết quả. Operator có thể mở hoặc tra cứu hồ sơ. | `POST` và `GET /api/trips/{id}/compensation` |

[Controllers của Trip](../backend/src/Services/Trip/Trip.Presentation/Controllers/) · [Các use case của chuyến](../backend/src/Services/Trip/Trip.Application/Features/Trip/) · [Xử lý sự kiện và bồi hoàn](../backend/src/Services/Trip/Trip.Infrastructure/Services/Messaging/TripEventHandler.cs)

## Công nghệ và vai trò

| Công nghệ hoặc pattern | Vai trò trong Trip |
|---|---|
| ASP.NET Core Web API, JWT Bearer và Keycloak | Cung cấp API cho Rider, Driver và Operator. Service kiểm tra vai trò và quyền trên chuyến. |
| Clean Architecture, CQRS và FluentValidation | Tách API, use case, quy tắc miền và hạ tầng. Command thay đổi chuyến, Query đọc dữ liệu, validation decorator kiểm tra đầu vào. |
| State Pattern | Mỗi trạng thái chuyến xác định hành động hợp lệ. Ví dụ, tài xế báo đến điểm đón trước khi bắt đầu chở khách. |
| EF Core, Npgsql và PostgreSQL | Lưu Rider, chuyến, lần thử thanh toán và hồ sơ bồi hoàn trong database riêng `ridelite_trip`. |
| HttpClient, token dịch vụ và BackgroundService | Gọi MatchingPricing để lấy giá, điều phối và giải phóng tài xế. Gọi Payment để tra phương thức. Worker thử lại yêu cầu giải phóng còn tồn. |
| RabbitMQ, Outbox/Inbox và Saga | Ghi thay đổi cùng sự kiện chờ phát, nhận sự kiện theo ID để tránh xử lý lặp, theo dõi yêu cầu bồi hoàn đến khi có kết quả từ Payment. |
| OpenTelemetry | Liên kết request HTTP với các bước gửi, nhận message và ghi nhận kết quả ghép chuyến. |

[Đăng ký service và worker](../backend/src/Services/Trip/Trip.Presentation/Program.cs) · [Các lớp State](../backend/src/Services/Trip/Trip.Domain/States/) · [Repository và cấu hình dữ liệu](../backend/src/Services/Trip/Trip.Infrastructure/Data/)
