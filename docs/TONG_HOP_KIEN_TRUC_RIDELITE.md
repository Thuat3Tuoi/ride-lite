# Tổng hợp kiến trúc phần mềm RideLite

RideLite tổ chức backend theo **kiến trúc microservices**. Trip quản lý vòng đời chuyến, MatchingPricing báo giá và ghép tài xế, còn Payment quản lý thu tiền, hoàn tiền và bút toán. Ba dịch vụ kết hợp HTTP với RabbitMQ. **Messaging** chuyển sự kiện giữa các dịch vụ, **Saga** phối hợp xử lý khi một nghiệp vụ liên quan đến nhiều dịch vụ, còn **OpenTelemetry** giúp theo dõi quá trình xử lý đó.

## 1. Kiến trúc hệ thống

| Kiến trúc hoặc cơ chế | Cách RideLite áp dụng |
|---|---|
| Microservices | Trip, MatchingPricing và Payment có API, logic nghiệp vụ và container riêng. [Cấu hình triển khai](../docker-compose.yml) |
| Database per Service | Mỗi service sở hữu một database PostgreSQL riêng. Trong Docker Compose, ba database nằm trên cùng một PostgreSQL instance. MatchingPricing dùng PostGIS để lọc tài xế trong bán kính điểm đón rồi sắp theo khoảng cách. [Khởi tạo database](../docker/init-db/) · [Truy vấn tài xế](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs) |
| Clean Architecture | Mỗi service có bốn project. Presentation nhận request, Application thực hiện use case, Domain chứa quy tắc nghiệp vụ, Infrastructure triển khai truy cập dữ liệu và tích hợp bên ngoài. [Cấu trúc solution](../backend/RideLite.slnx) |
| API Gateway | YARP định tuyến request đến service tương ứng. Gateway cũng kiểm tra JWT và giới hạn tần suất gọi API. [Cấu hình Gateway](../backend/src/Gateway/ApiGateway/Program.cs) · [Rate limiting](../backend/src/Gateway/ApiGateway/GatewayRateLimiting.cs) |
| API Composition | Khi client yêu cầu tổng quan chuyến, Gateway đọc Trip để lấy mã tham chiếu, sau đó lấy thông tin tài xế nếu đã được gán và tra thanh toán. Hai truy vấn được thực hiện song song rồi ghép thành một response. [TripOverviewEndpoint](../backend/src/Gateway/ApiGateway/TripOverviewEndpoint.cs) |
| HTTP đồng bộ và xử lý hướng sự kiện | Trip gọi HTTP sang MatchingPricing khi cần giá để phản hồi Rider. Khi yêu cầu mở thanh toán, Trip phát sự kiện để Payment tiếp tục xử lý qua RabbitMQ. [Sơ đồ kiến trúc và vòng đời chuyến](KIEN_TRUC_VA_VONG_DOI_CHUYEN.md) |

## 2. Luồng thanh toán minh họa Messaging và Saga

1. Khi tài xế trả khách, Trip chuyển chuyến sang `PAYMENT_PENDING` và ghi sự kiện `trip.payment-requested` vào Outbox trong cùng transaction.
2. Worker phát sự kiện lên RabbitMQ. Payment nhận yêu cầu và xử lý mở khoản thu. Với tiền mặt, khoản thu chờ xác nhận của nhân viên. Với SePay Sandbox, Payment chờ IPN hợp lệ từ nhà cung cấp.
3. Khi đã xác nhận thu tiền, Payment phát `payment.settled`. Trip đối chiếu khoản thu với cước chuyến. Với chuyến đang chờ thanh toán và khoản thu hợp lệ, Trip chuyển chuyến sang `COMPLETED`.
4. **Nhánh Saga bồi hoàn** xảy ra nếu xác nhận thu đúng cước đến khi chuyến đã ở `CANCELLED` hoặc `NO_DRIVER_FOUND` và Trip chưa ghi nhận thanh toán. Trip mở hồ sơ bồi hoàn và phát `trip.compensation-requested`. Payment xử lý khoản hoàn rồi phát kết quả. Trip theo dõi hồ sơ cho đến khi có xác nhận hoàn đủ hoặc ghi nhận hoàn thất bại.

Mở hồ sơ hoàn và hoàn tiền thành công là hai thời điểm khác nhau. Cặp sự kiện `payment.compensation-refund-opened` và `payment.compensation-refund-settled` cho phép Trip phân biệt hai thời điểm này. [Danh mục sự kiện](../backend/src/BuildingBlocks/RideLite.Messaging/RideEvent.cs) · [Xử lý phía Trip](../backend/src/Services/Trip/Trip.Infrastructure/Services/Messaging/TripEventHandler.cs) · [Xử lý phía Payment](../backend/src/Services/Payment/Payment.Infrastructure/Services/Messaging/PaymentEventHandler.cs)

## 3. Độ tin cậy của messaging

| Cơ chế | Tình huống được xử lý |
|---|---|
| Publish/Subscribe | Producer phát sự kiện vào topic exchange `ridelite.events`. Mỗi service có queue riêng và đăng ký routing key cần nhận. Ví dụ, Payment nhận `trip.payment-requested`, còn Trip nhận `payment.settled`. |
| Transactional Outbox | Service lưu thay đổi nghiệp vụ và sự kiện trong một transaction. Nếu RabbitMQ tạm ngừng sau khi database đã commit, worker vẫn có thể đọc sự kiện chưa phát từ Outbox để gửi lại. |
| Inbox và Idempotent Consumer | Consumer ghi ID sự kiện vào Inbox trong cùng transaction với thay đổi nghiệp vụ. Khi broker giao lại cùng message, consumer nhận ra ID cũ và bỏ qua lần xử lý trùng. |
| Publisher confirms và manual ACK | Bên phát chờ broker xác nhận đã nhận message. Bên nhận chủ động ACK sau khi xử lý thành công hoặc sau khi đã gửi thành công bản sao sang hàng đợi lỗi. |
| Retry và Dead-Letter Queue | Consumer thử tối đa **3 lần xử lý** đối với lỗi tạm thời, có khoảng chờ giữa các lần. Lỗi cố định hoặc lỗi đã hết lượt thử được chuyển sang queue có hậu tố `.dead`. |
| Eventual Consistency | Payment có thể đã ghi nhận thu tiền trong khi Trip vẫn hiển thị đang chờ. Trạng thái hai bên được đồng bộ khi Trip xử lý sự kiện xác nhận thanh toán. |

Retry xử lý trường hợp một bước chưa thực hiện thành công. Saga bồi hoàn xử lý trường hợp tiền **đã thu thành công** nhưng trạng thái chuyến đòi hỏi một nghiệp vụ hoàn tiền. [RabbitMQ worker](../backend/src/BuildingBlocks/RideLite.Messaging/RabbitMqWorker.cs) · [Chính sách retry](../backend/src/BuildingBlocks/RideLite.Messaging/EventRetryPolicy.cs)

## 4. Quan sát hệ thống bằng OpenTelemetry

| Thành phần | Vai trò trong RideLite |
|---|---|
| OpenTelemetry SDK | Thu trace của ASP.NET Core, HTTP client và các bước publish/consume RabbitMQ. Trace context được lưu cùng sự kiện Outbox và truyền tiếp qua RabbitMQ để theo dõi một luồng xử lý qua nhiều service. |
| OpenTelemetry Collector | Nhận dữ liệu qua OTLP, gom theo lô, chuyển trace tới Jaeger, log tới Loki và cung cấp endpoint metric để Prometheus thu thập. |
| Jaeger | Xem từng span trong một trace. Ví dụ, khi Trip chậm nhận kết quả thanh toán, có thể lần theo các bước publish và consume của sự kiện. |
| Prometheus | Theo dõi tỷ lệ ghép tài xế thành công, tỷ lệ lỗi thanh toán và độ trễ ghép tài xế p95. Các chỉ số này cho thấy xu hướng trên nhiều chuyến. |
| Loki | Tập trung log HTTP và worker RabbitMQ. Khi message vào queue lỗi, log worker ghi queue, message ID, số lần xử lý và loại lỗi để tra cứu. |

[Cấu hình SDK và metric nghiệp vụ](../backend/src/BuildingBlocks/RideLite.Messaging/RideLiteTelemetry.cs) · [Pipeline của Collector](../docker/observability/otel-collector.yml) · [Quy tắc Prometheus](../docker/observability/ridelite-rules.yml)

## 5. Các pattern trong mã nguồn

| Pattern | Ví dụ trong đồ án |
|---|---|
| State | Mỗi trạng thái chuyến quy định các hành động hợp lệ. Sau khi tài xế nhận chuyến, luồng đón khách đi qua `DRIVER_ACCEPTED` → `DRIVER_ARRIVED` → `IN_PROGRESS`. [Các lớp State](../backend/src/Services/Trip/Trip.Domain/States/) |
| Strategy và Factory | MatchingPricing đóng gói cách tính giá thường, giá tăng và giá giảm thành các Strategy. Factory chọn phương thức dựa trên số tài xế gần điểm đón và quy tắc đã cấu hình. [PricingStrategyFactory](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Pricing/Factory/PricingStrategyFactory.cs) |
| CQRS ở tầng Application | Command thay đổi dữ liệu, Query đọc dữ liệu. Ví dụ, Payment có handler riêng cho việc tạo bút toán và truy vấn các bút toán của một khoản thu. [Use case bút toán](../backend/src/Services/Payment/Payment.Application/Features/LedgerEntry/) |
| Repository và Dependency Injection | Logic xử lý sự kiện của Trip dùng interface để yêu cầu mở hồ sơ bồi hoàn. Infrastructure cung cấp repository triển khai bằng EF Core. [Interface](../backend/src/Services/Trip/Trip.Application/Abstractions/Data/ITripCompensationRepository.cs) · [Repository](../backend/src/Services/Trip/Trip.Infrastructure/Data/Repositories/TripCompensationRepository.cs) |
| Decorator | Validation decorator bọc command/query handler, kiểm tra dữ liệu đầu vào trước khi chuyển quyền xử lý cho handler nghiệp vụ. [Validation decorators](../backend/src/Services/Trip/Trip.Application/Common/Validation/) |
| Background Worker | Worker xử lý những tác vụ tiếp tục sau khi HTTP request đã kết thúc, chẳng hạn thu hồi lời mời tài xế hết hạn hoặc thử lại yêu cầu giải phóng tài xế. [OfferExpiryWorker](../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/Workers/OfferExpiryWorker.cs) · [DriverReleaseWorker](../backend/src/Services/Trip/Trip.Presentation/Workers/DriverReleaseWorker.cs) |

## 6. Xác thực và tích hợp ngoài hệ thống

- **Keycloak, OpenID Connect và JWT.** Keycloak xác thực người dùng và cấp access token. Gateway kiểm tra JWT, còn từng service kiểm tra quyền truy cập tài nguyên nghiệp vụ. [Thành phần bảo mật](../backend/src/BuildingBlocks/RideLite.Security/)
- **SePay Sandbox và IPN.** Payment tiếp nhận thông báo giao dịch từ SePay để xác nhận thanh toán online. Luồng xác nhận hoàn có thể cần đối chiếu kết quả từ nhà cung cấp. [Tích hợp SePay](../backend/src/Services/Payment/Payment.Infrastructure/Services/SePay/) · [Kịch bản đặt xe và thanh toán](KICH_BAN_DAT_XE_VA_THANH_TOAN.md)

Tài liệu tổng hợp theo mã nguồn và cấu hình triển khai trong repository. Trạng thái vận hành của các container phụ thuộc vào môi trường chạy.
