# Đối chiếu yêu cầu backend RideLite

## Đạt

| Mục trong đề | Yêu cầu đã đáp ứng |
|---|---|
| §1, §2.4, §3.3 | Có ba dịch vụ nghiệp vụ gồm Trip, MatchingPricing và Payment. Mỗi dịch vụ sở hữu một database PostgreSQL và dùng tài khoản truy cập riêng. |
| §3.1–3.2, §9.3 | Gateway YARP định tuyến, xác thực JWT từ Keycloak và giới hạn tần suất gọi API. Các service kiểm tra vai trò và quyền truy cập tài nguyên. |
| §3.1 | `GET /api/trips/{id}/overview` tổng hợp thông tin chuyến, tài xế và thanh toán cho Rider của chuyến, tài xế được phân công hoặc operator. [Hướng dẫn API](../backend/src/Gateway/ApiGateway/README.md#chi-tiết-chuyến-tổng-hợp) |
| §2.2–2.3, §5.2 | Rider có thể yêu cầu báo giá, xác nhận hoặc từ chối. Cước được tính theo công thức trong đề với ba chiến lược giá thường, tăng giá và khuyến mãi. |
| §2.2, §4, §5.2 | Matching dùng PostGIS tìm tài xế khả dụng gần nhất. Khi tài xế từ chối, hệ thống mời người kế tiếp và dừng khi vượt ngưỡng hoặc hết ứng viên. |
| **§4, §9.2 – Xử lý lời mời hết hạn** | MatchingPricing tự đánh dấu `EXPIRED` khi quá hạn 30 giây và mời tài xế phù hợp kế tiếp. Lời mời hết hạn và bị từ chối dùng chung giới hạn `MaxRetries`. Mặc định có tối đa 4 lời mời, tính cả lần đầu. Khi hết lượt hoặc hết ứng viên, chuyến chuyển `NO_DRIVER_FOUND`. Nhận muộn trả `409 / 3021`. Chuyến đang tìm tài xế có lời mời đã ở `EXPIRED` từ trước bản sửa có thể tiếp tục bằng `confirm-quote`. [Tác vụ xử lý hết hạn](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Workers/OfferExpiryWorker.cs) · [Kiểm thử](../backend/tests/MatchingPricing.Integration.Tests/Controllers/AssignmentExpiryTests.cs) |
| §2.2, §4, §5.1 | Trip quản lý các trạng thái nhận chuyến, đến điểm đón, đón khách, trả khách, chờ thanh toán và đã thanh toán. |
| §2.2 bước 7 | Khi trả khách, Trip lưu yêu cầu thanh toán vào Outbox cùng trạng thái chuyến. Payment nhận sự kiện qua RabbitMQ, mở checkout theo cước đã chốt và phản hồi kết quả để Trip hiển thị. |
| §2.2 bước 8, §4 | Khi nhận xác nhận thu, Trip chuyển chuyến sang `COMPLETED`, ghi thời điểm kết thúc và xếp lịch trả tài xế về trạng thái khả dụng. |
| §4, §5.3 | Payment hỗ trợ thu tiền mặt, thanh toán qua SePay Sandbox, ghi sổ kép và hoàn tiền mặt. Checkout dùng cùng khóa chống trùng khi thử lại, giới hạn số lượt và giữ trạng thái chờ nếu chưa xác định được kết quả. |
| §6–8 | Backend dùng .NET, EF Core, xUnit và Docker Compose. Mã nguồn tách tính giá khỏi lưu trữ, tiêm phụ thuộc qua interface và áp dụng State cho chuyến đi, Strategy cho giá, Repository cho dữ liệu, Factory cho trạng thái và chiến lược giá. |
| §6.3 | Bộ kiểm thử chung xác minh hậu điều kiện giá không âm cho mọi `PricingMethod` với các đầu vào hợp lệ ở giá trị biên. [Kiểm thử Strategy](../backend/tests/MatchingPricing.Application.Tests/Features/Pricing/PricingStrategyTests.cs) |
| §6.4 | `ITripReader` cung cấp truy vấn và `ITripWriter` cung cấp thao tác ghi. Thành phần chỉ truy vấn phụ thuộc vào `ITripReader`. |
| §7 | `PaymentMethodFactory` tạo đối tượng phương thức tiền mặt hoặc SePay cho cả lệnh tạo thanh toán và sự kiện mở checkout. API danh sách phương thức dùng cùng Factory để lấy các lựa chọn đang khả dụng. [PaymentMethodFactory](../backend/src/Services/Payment/Payment.Application/Features/Checkout/PaymentMethodFactory.cs) |
| §7, §9.2 | Phần mở rộng có RabbitMQ, Transactional Outbox, Inbox chống xử lý lặp và hàng đợi lỗi. |
| §5.3, §9.2 | Saga tự mở hồ sơ bồi thường khi nhận xác nhận đã thu đúng cước cho chuyến đã hủy hoặc kết thúc do không tìm được tài xế. Payment mở hồ sơ hoàn với khóa chống trùng theo mã bồi thường. |
| §9.2 | Consumer RabbitMQ chỉ thử lại lỗi tạm thời với exponential backoff và jitter. Thông điệp lỗi cố định hoặc đã hết lượt thử được đưa vào hàng đợi lỗi. |
| §9.3 | OpenTelemetry truyền trace qua HTTP và RabbitMQ. Jaeger lưu trace, Prometheus theo dõi tỉ lệ ghép được tài xế, thời gian matching, độ trễ API, tỉ lệ thanh toán lỗi và độ dài hàng đợi. |
| **§9.3 – Ý nghĩa của chỉ số nghiệp vụ** | Tỉ lệ đặt xe thành công lấy số chuyến được tài xế nhận chia cho số chuyến đã có kết quả tìm tài xế, gồm nhận chuyến, hết ứng viên hoặc bị hủy khi đang tìm. Tỉ lệ thanh toán lỗi lấy số checkout bị từ chối qua RabbitMQ và khoản thu thất bại chia cho tổng số kết quả lỗi và thu thành công. Prometheus tính trên cửa sổ 15 phút và để trống khi chưa có kết quả. [Định nghĩa và mẫu số](../README.md) · [Quy tắc Prometheus](../docker/observability/ridelite-rules.yml) |
| §9.3 | OpenTelemetry Collector chuyển log đến Loki. `trace_id` và `span_id` liên kết log HTTP/RabbitMQ với Jaeger và exemplar của metric trong Prometheus. [Cách tra cứu](../README.md#liên-kết-log-trace-và-metric) |
