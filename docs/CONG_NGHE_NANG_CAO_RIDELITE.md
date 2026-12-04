# Công nghệ và kỹ thuật nâng cao trong RideLite

Khi Rider đặt xe, MatchingPricing phải tìm được tài xế có vị trí còn mới. Khi trả khách, Trip và Payment phải thống nhất kết quả thu tiền dù hai dịch vụ dùng hai database riêng. Tài liệu này tổng hợp các công nghệ và cơ chế RideLite dùng để giải quyết những bài toán đó, dựa trên mã nguồn và cấu hình trong repository.

| Bài toán | Công nghệ và kỹ thuật | Thành phần sử dụng |
|---|---|---|
| Trao đổi sự kiện và xử lý lỗi giao nhận | RabbitMQ, Outbox/Inbox, publisher confirms, retry, dead-letter queue | Trip, MatchingPricing, Payment |
| Khôi phục tính nhất quán khi tiền đã thu cho chuyến bị hủy | Saga theo sự kiện, giao dịch bù, khóa chống trùng | Trip, Payment |
| Tìm tài xế gần điểm đón và xử lý lời mời hết hạn | PostGIS, chỉ mục GiST, EF Core concurrency token, background worker | MatchingPricing |
| Xác nhận chuyển khoản và đối soát hoàn tiền | SePay Sandbox, HMAC-SHA256, idempotency key | Payment |
| Xác thực người dùng và lời gọi nội bộ | Keycloak, OpenID Connect, JWT Bearer, OAuth 2.0 Client Credentials | Gateway và ba service |
| Tổng hợp dữ liệu và kiểm soát lưu lượng | YARP, API Composition, fixed-window rate limiting | API Gateway |
| Theo dõi một chuyến qua HTTP và hàng đợi | OpenTelemetry, OTLP Collector, Jaeger, Loki, Prometheus | Gateway và ba service |

## 1. RabbitMQ và PostgreSQL bảo đảm giao nhận sự kiện

Khi trả khách, Trip ghi trạng thái chờ thanh toán và sự kiện `trip.payment-requested` vào **Transactional Outbox** trong cùng một transaction. Worker đọc Outbox và phát lên topic exchange `ridelite.events`. RabbitMQ định tuyến sự kiện đến queue của Payment theo routing key. Nếu broker tạm ngừng sau khi Trip đã lưu chuyến, sự kiện vẫn còn trong database để gửi tiếp. [Hợp đồng sự kiện](../backend/src/BuildingBlocks/RideLite.Messaging/RideEvent.cs) · [RabbitMQ worker](../backend/src/BuildingBlocks/RideLite.Messaging/RabbitMqWorker.cs)

| Tình huống | Cách mã nguồn xử lý |
|---|---|
| Nhiều worker cùng đọc Outbox | PostgreSQL dùng `FOR UPDATE SKIP LOCKED` để chọn một bản ghi chưa phát và bỏ qua bản ghi worker khác đang khóa. Worker chờ publisher confirm rồi mới ghi `PublishedAt`. |
| Broker đã nhận nhưng worker dừng trước khi ghi `PublishedAt` | Sự kiện có thể được phát lại. Consumer chèn ID vào Inbox với `ON CONFLICT DO NOTHING`. Chỉ lần chèn thành công mới chạy handler. Inbox và thay đổi nghiệp vụ được commit cùng nhau trước khi ACK. |
| Handler gặp lỗi tạm thời | Consumer xử lý tối đa ba lần. Khoảng chờ tăng theo exponential backoff và có jitter để các lần thử lại bớt trùng thời điểm. |
| Message lỗi cố định hoặc đã hết lượt thử | Worker gửi bản sao vào queue có hậu tố `.dead`, kèm số lần thử và loại lỗi. Sau khi broker xác nhận bản sao, worker mới ACK message gốc. |

[Triển khai publish, consume và ACK](../backend/src/BuildingBlocks/RideLite.Messaging/RabbitMqWorker.cs) · [Phân loại lỗi và giới hạn retry](../backend/src/BuildingBlocks/RideLite.Messaging/EventRetryPolicy.cs) · [Cách tính backoff và jitter](../backend/src/BuildingBlocks/SharedKernel/Retry/RetryBackoff.cs)

## 2. Saga bồi hoàn giữa Trip và Payment

Payment xác nhận đã thu đúng cước, nhưng khi Trip nhận được `payment.settled`, chuyến đã ở `CANCELLED` hoặc `NO_DRIVER_FOUND` và chưa ghi nhận khoản thu. Tiền đã thực sự được thu nên thao tác bù là mở và theo dõi một khoản hoàn.

1. Trip đối chiếu mã khoản thu và số tiền, lưu hồ sơ bồi hoàn rồi phát `trip.compensation-requested`.
2. Payment kiểm tra số tiền đã hoàn hoặc đang được giữ cho các hồ sơ hoàn. Nếu còn thiếu, Payment mở khoản hoàn cho phần còn lại. Khóa chống trùng giúp xử lý yêu cầu bồi hoàn được gửi lại.
3. Payment phát sự kiện khi mở hồ sơ, khi xác nhận hoàn hoặc khi hoàn thất bại. Trip đối chiếu mã hồ sơ, mã khoản thu và số tiền trước khi cập nhật. Hồ sơ có thể ở trạng thái chờ trong thời gian nhà cung cấp chưa xác nhận.

Đây là **Saga theo sự kiện**. Mỗi service commit phần nghiệp vụ của mình, còn sự kiện kết quả nối hai giao dịch cục bộ. [Xử lý phía Trip](../backend/src/Services/Trip/Trip.Infrastructure/Services/Messaging/TripEventHandler.cs) · [Xử lý phía Payment](../backend/src/Services/Payment/Payment.Infrastructure/Services/Messaging/PaymentEventHandler.cs)

## 3. PostGIS và kiểm soát đồng thời khi ghép tài xế

MatchingPricing chuyển tọa độ điểm đón sang kiểu `geography` với SRID 4326. PostgreSQL lọc các tài xế đang sẵn sàng, có vị trí cập nhật trong một giờ gần nhất và chưa được mời cho chuyến. Hàm `ST_DWithin` lọc theo bán kính tính bằng mét. Cột vị trí có chỉ mục **GiST**. Kết quả được sắp theo `ST_Distance`, rồi theo ID nếu khoảng cách bằng nhau, trước khi áp dụng `LIMIT`. [Truy vấn tìm tài xế](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs) · [Cấu hình chỉ mục](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Configurations/DriverConfiguration.cs)

Danh sách ứng viên chỉ phản ánh thời điểm truy vấn. Khi cập nhật tài xế, repository hỗ trợ khóa dòng bằng `FOR UPDATE`, còn EF Core dùng `ActiveTripId` làm **concurrency token** để phát hiện thay đổi cạnh tranh. Nếu tài xế không phản hồi, `OfferExpiryWorker` xử lý lời mời hết hạn và luồng điều phối có thể chuyển sang ứng viên tiếp theo. [Repository tài xế](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs) · [Worker xử lý hết hạn](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Workers/OfferExpiryWorker.cs) · [Điều phối lời mời](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Assignment/AssignmentDispatch.cs)

## 4. SePay Sandbox, xác thực webhook và đối soát hoàn tiền

| Luồng của Payment | Kỹ thuật được áp dụng |
|---|---|
| Nhận IPN của Cổng thanh toán SePay v1 | Payment xác minh header `X-Secret-Key` trước khi xử lý nội dung thông báo. [IPN controller](../backend/src/Services/Payment/Payment.Presentation/Controllers/SePayIpnController.cs) |
| Nhận thông báo chuyển khoản SePay v2 | Payment kiểm tra timestamp trong cửa sổ ±5 phút, tính **HMAC-SHA256** trên timestamp và body gốc rồi so sánh chữ ký bằng `FixedTimeEquals`. Với giao dịch tiền vào hợp lệ, service chuyển tài khoản ảo, mã tham chiếu và số tiền sang bước xác nhận thu. [Webhook v2](../backend/src/Services/Payment/Payment.Presentation/Controllers/SePayV2WebhookController.cs) |
| Gửi và đối soát lệnh hoàn v2 | Lần gửi lệnh dùng `X-Idempotency-Key` được tạo từ khóa đã lưu của hồ sơ. Khi đã có mã hoàn của SePay, lần xử lý sau tra lại mã đó. Payment đối chiếu đơn, giao dịch, tiền tệ, số tiền và trạng thái trước khi ghi kết quả. [HTTP client SePay](../backend/src/Services/Payment/Payment.Infrastructure/Services/SePay/SePayV2Client.cs) · [Handler đối soát](../backend/src/Services/Payment/Payment.Application/Features/Refund/Commands/ReconcileSePayV2Refund/ReconcileSePayV2RefundHandler.cs) |

## 5. Keycloak và xác thực giữa các service

Người dùng đăng nhập qua Keycloak. Gateway và các service dùng JWT Bearer để xác thực access token và áp quyền theo vai trò. Đối với tác vụ do hệ thống khởi tạo, service dùng **OAuth 2.0 Client Credentials** để lấy token mang danh tính của chính service. Ví dụ, khi Trip yêu cầu MatchingPricing điều phối, endpoint nội bộ kiểm tra vai trò của Trip Service. [Thành phần xác thực](../backend/src/BuildingBlocks/RideLite.Security/Authentication/) · [Client lấy token](../backend/src/BuildingBlocks/RideLite.Security/ServiceTokens/ClientCredentialsTokenClient.cs) · [Endpoint điều phối](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Controllers/AssignmentsController.cs)

Token dịch vụ được cache trong bộ nhớ. Khi còn dưới khoảng 15 giây trước hạn, lần gọi tiếp theo sẽ lấy token mới. `SemaphoreSlim` điều phối truy cập cache để nhiều request đồng thời có thể dùng lại token vừa lấy. [Cache token dịch vụ](../backend/src/BuildingBlocks/RideLite.Security/ServiceTokens/CachedServiceAccessTokenProvider.cs)

## 6. YARP, tổng hợp API và giới hạn tần suất

YARP định tuyến request qua Gateway đến ba service. Riêng `GET /api/trips/{id}/overview` áp dụng **API Composition**. Gateway đọc chuyến trước để lấy mã tham chiếu, sau đó tra tài xế nếu chuyến đã có người nhận và tra khoản thanh toán song song. Các lời gọi dùng token của người dùng và dùng chung thời hạn năm giây. Gateway kiểm tra dữ liệu trả về có khớp chuyến trước khi ghép kết quả. [Đăng ký YARP](../backend/src/Gateway/ApiGateway/Program.cs) · [TripOverviewEndpoint](../backend/src/Gateway/ApiGateway/TripOverviewEndpoint.cs)

Gateway dùng **fixed-window rate limiting**. API thông thường chia hạn mức theo route và danh tính người dùng, còn callback SePay chia theo route và địa chỉ IP. Khi vượt hạn mức, Gateway trả HTTP 429 và kèm `Retry-After` nếu limiter cung cấp thời gian chờ. [Rate limiter](../backend/src/Gateway/ApiGateway/GatewayRateLimiting.cs) · [Chính sách theo route](../backend/src/Gateway/ApiGateway/appsettings.json)

## 7. OpenTelemetry, Jaeger, Loki và Prometheus

Một request trả khách có thể kết thúc trước khi Payment nhận được message. RideLite lưu **trace context** cùng Outbox, sau đó truyền `traceparent` và `tracestate` qua header RabbitMQ. Nhờ vậy, span xử lý HTTP, span phát sự kiện và span nhận sự kiện có thể được lần theo trong cùng trace. Ứng dụng xuất dữ liệu bằng OTLP khi được cấu hình endpoint của Collector. [Khởi tạo telemetry](../backend/src/BuildingBlocks/RideLite.Messaging/RideLiteTelemetry.cs) · [Truyền trace qua RabbitMQ](../backend/src/BuildingBlocks/RideLite.Messaging/RabbitMqWorker.cs)

| Công cụ | Câu hỏi có thể trả lời từ dữ liệu của RideLite |
|---|---|
| **Jaeger** | Với một chuyến cụ thể, Trip đã phát sự kiện chưa và Payment đã bắt đầu xử lý chưa? Các span producer/consumer mang mã chuyến và mã message. |
| **Loki** | Worker nào đã chuyển message sang hàng đợi lỗi, sau bao nhiêu lần thử và vì loại lỗi nào? |
| **Prometheus** | Trong 15 phút gần nhất, tỷ lệ ghép tài xế thành công, tỷ lệ thanh toán lỗi và độ trễ p95 khi ghép tài xế là bao nhiêu? Prometheus cũng thu metric trực tiếp từ RabbitMQ để quan sát độ sâu hàng đợi. |

[Các pipeline của Collector](../docker/observability/otel-collector.yml) · [Quy tắc tính chỉ số](../docker/observability/ridelite-rules.yml) · [Nguồn thu metric](../docker/observability/prometheus.yml)
