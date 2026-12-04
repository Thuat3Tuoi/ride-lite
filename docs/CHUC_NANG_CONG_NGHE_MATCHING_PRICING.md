# MatchingPricing Service — Chức năng và công nghệ

MatchingPricing trả lời hai câu hỏi khi Rider đặt chuyến: giá dự kiến là bao nhiêu và tài xế nào có thể nhận chuyến. Service sở hữu hồ sơ tài xế, vị trí, trạng thái sẵn sàng và các lời mời nhận chuyến.

## Chức năng

| Chức năng | Cách xử lý | API tiêu biểu |
|---|---|---|
| Quản lý tài xế | Operator tạo và liệt kê tài xế. Tài xế cập nhật vị trí, trạng thái hoạt động và xem hồ sơ theo quyền. | `POST /api/drivers`, `GET /api/drivers/{id}`, `POST /api/drivers/{id}/location` và `/status` |
| Tính giá theo tham số | Tính giá từ quãng đường, thời gian, đơn giá, phụ phí, thuế và phương thức tính giá trong yêu cầu. | `POST /api/price-calculations` |
| Ước tính cước theo hành trình | Nhận tọa độ đón và trả, tính khoảng cách, xét số tài xế đủ điều kiện quanh điểm đón rồi trả giá, tiền tệ và chiến lược đã dùng. | `POST /api/price-estimates` |
| Chọn ứng viên và gửi lời mời | Lọc tài xế sẵn sàng có vị trí còn hiệu lực, ưu tiên người gần điểm đón và bỏ qua người đã được mời cho chuyến đó. Trip gọi endpoint điều phối nội bộ. Operator cũng có API tạo lời mời. | Nội bộ: `POST /internal/dispatch/{tripId}`. Qua Gateway: `POST /api/assignments` |
| Xử lý lời mời | Tài xế tra lời mời của mình, nhận hoặc từ chối. Worker phát hiện lời mời hết hạn để mời người kế tiếp. Với cấu hình mặc định, một chuyến có tối đa bốn lượt mời tự động. Hết ứng viên hoặc hết lượt thì báo cho Trip. | `GET /api/assignments/me`, `POST /api/assignments/{id}/accept` và `/reject` |
| Giải phóng tài xế | Nhận yêu cầu nội bộ từ Trip hoặc sự kiện chuyến đã kết thúc, đã hủy. Service kiểm tra chuyến hiện tại của tài xế trước khi giải phóng để tài xế có thể nhận cuốc tiếp theo. | Nội bộ: `POST /internal/dispatch/{tripId}/release-driver` |

[Controllers của MatchingPricing](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Controllers/) · [Điều phối lời mời](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Assignment/AssignmentDispatch.cs) · [Xử lý sự kiện giải phóng tài xế](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Services/Messaging/MatchingEventHandler.cs)

## Công nghệ và vai trò

| Công nghệ hoặc pattern | Vai trò trong MatchingPricing |
|---|---|
| ASP.NET Core Web API, JWT Bearer và Keycloak | Phân quyền thao tác của tài xế, Operator và Trip Service. HttpClient gắn token dịch vụ khi gọi Trip. |
| EF Core, Npgsql, PostgreSQL/PostGIS và NetTopologySuite | Lưu dữ liệu trong `ridelite_matching_pricing`. Truy vấn dùng `ST_DWithin` để lọc bán kính và `ST_Distance` để ưu tiên tài xế gần nhất. |
| Strategy và Factory | Chọn một trong ba cách tính giá. Theo cấu hình mặc định, đúng một tài xế gần điểm đón áp dụng Surge, từ năm tài xế áp dụng Discounted, các trường hợp còn lại dùng Regular. |
| Clean Architecture, CQRS và FluentValidation | Tách các use case tính giá, đăng ký tài xế, nhận và từ chối lời mời thành handler riêng. |
| BackgroundService | `OfferExpiryWorker` quét các lời mời quá hạn. Chu kỳ quét mặc định là hai giây. |
| RabbitMQ và Outbox/Inbox | Phát `trip.accepted` khi tài xế nhận chuyến và nhận `trip.ride-completed`, `trip.ride-cancelled` để giải phóng tài xế. Inbox xử lý trường hợp broker giao lại cùng message. |
| OpenTelemetry | Theo dõi request liên dịch vụ, message và thời gian ghép tài xế qua metric `ridelite.matching.duration`. |

[Truy vấn tài xế](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs) · [Factory chọn giá](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Pricing/Factory/PricingStrategyFactory.cs) · [Cấu hình ngưỡng và số lần thử](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/appsettings.json) · [Đăng ký worker và telemetry](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Program.cs)
