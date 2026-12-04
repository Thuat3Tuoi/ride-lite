# Payment Service — Chức năng và công nghệ

Payment sở hữu khoản thu, khoản hoàn và bút toán. Trip gửi mã chuyến, phương thức và số tiền cần thu. Payment mở giao dịch, xác nhận kết quả theo từng phương thức và thông báo lại cho Trip.

## Chức năng

Các API trong bảng dùng đường dẫn qua Gateway.

| Chức năng | Cách xử lý | API tiêu biểu |
|---|---|---|
| Tra phương thức và mở checkout | Trả các phương thức khả dụng theo cấu hình. Tiền mặt dùng `CASH`. Các phương thức online gồm `BANK_TRANSFER`, `CARD` và `NAPAS_BANK_TRANSFER`. Khi đủ cấu hình v2, chuyển khoản mới dùng tài khoản ảo theo đơn. | `GET /api/payment-methods`, `POST /api/payments`, `GET /api/payments/{id}/checkout` |
| Tra cứu và xử lý khoản thu | Tra theo mã giao dịch hoặc mã chuyến. Operator xác nhận tiền mặt sau khi thực thu. Người có quyền có thể hủy khoản tiền mặt đang chờ. Giao dịch online chờ xác nhận từ SePay. | `GET /api/payments/{id}`, `GET /api/payments?tripId={id}`, các thao tác `confirm-cash`, `cancel` |
| Nhận kết quả từ SePay Sandbox | Cổng thanh toán v1 gửi IPN. Luồng chuyển khoản v2 gửi webhook để Payment đối chiếu tài khoản ảo, tham chiếu và số tiền. URL quay về sau checkout phục vụ người dùng, còn callback từ nhà cung cấp là đầu vào xác nhận khoản thu online. | `POST /api/payment-notifications/sepay`, `POST /api/payment-notifications/sepay-v2`, `GET /api/payments/checkout-return` |
| Hoàn tiền và đối soát | Operator mở hồ sơ trên khoản thu thành công. Payment tính số dư còn được hoàn, theo dõi xử lý và ghi nhận bằng chứng tương ứng: biên nhận tiền mặt, giao dịch void thẻ, chứng từ quyết toán hoặc kết quả hoàn qua SePay v2. | `POST /api/refunds`, các thao tác `process`, `complete`, `confirm-sepay-void`, `confirm-settlement-receipt`, `reconcile-sepay-v2` |
| Quản lý bút toán | Lưu bút toán cho khoản thu và khoản hoàn. Operator có API ghi và tra cứu bút toán tương ứng để đối chiếu với giao dịch. | `GET` và `POST /api/payment-ledger-entries`, `GET` và `POST /api/refund-ledger-entries` |
| Đồng bộ với Trip và tham gia Saga | Nhận yêu cầu mở thanh toán hoặc bồi hoàn qua RabbitMQ, phát trạng thái checkout, kết quả thu và hoàn. Operator có thể xem trạng thái công việc đồng bộ kết quả thu qua HTTP với Trip và yêu cầu worker thử lại. | `GET /api/payments/{id}/trip-sync`, `POST /api/payments/{id}/trip-sync/retry` |

[Controllers của Payment](../backend/src/Services/Payment/Payment.Presentation/Controllers/) · [Nghiệp vụ checkout](../backend/src/Services/Payment/Payment.Application/Features/Checkout/) · [Xử lý sự kiện từ Trip](../backend/src/Services/Payment/Payment.Infrastructure/Services/Messaging/PaymentEventHandler.cs)

## Công nghệ và vai trò

| Công nghệ hoặc pattern | Vai trò trong Payment |
|---|---|
| ASP.NET Core Web API, JWT Bearer và Keycloak | Bảo vệ API người dùng và các thao tác vận hành như xác nhận tiền mặt, xử lý hoàn hoặc quản lý bút toán. |
| Payment Method Factory và HttpClient | Factory chọn cách mở checkout theo phương thức và cấu hình. HTTP client chuyên biệt tra đơn SePay hoặc gọi API v2 trong môi trường Sandbox. |
| Xác thực callback | IPN v1 kiểm tra header `X-Secret-Key`. Webhook v2 kiểm tra timestamp và chữ ký HMAC-SHA256 trên nội dung request trước khi xử lý. |
| Clean Architecture, CQRS, FluentValidation, EF Core và Npgsql | Tách use case thu, hoàn và tra cứu. Lưu giao dịch, bút toán và trạng thái đồng bộ ở PostgreSQL riêng `ridelite_payment`. |
| RabbitMQ, Outbox/Inbox và BackgroundService | Công bố kết quả đã ghi nhận, tránh xử lý lại cùng message. `TripPaymentSyncWorker` xử lý các công việc đồng bộ HTTP cần thử lại. |
| OpenTelemetry | Ghi nhận kết quả thu thành công, thất bại hoặc từ chối checkout và liên kết các bước HTTP, RabbitMQ theo trace. |

[Factory phương thức](../backend/src/Services/Payment/Payment.Application/Features/Checkout/PaymentMethodFactory.cs) · [IPN v1](../backend/src/Services/Payment/Payment.Presentation/Controllers/SePayIpnController.cs) · [Webhook v2](../backend/src/Services/Payment/Payment.Presentation/Controllers/SePayV2WebhookController.cs) · [Cấu hình tích hợp và worker](../backend/src/Services/Payment/Payment.Presentation/Program.cs)
