# Định tuyến API RideLite

API Gateway dùng YARP để chọn cluster theo resource. Route công khai bắt đầu bằng `/api`. Sau khi chọn route, YARP dùng `PathRemovePrefix` để bỏ `/api` trước khi chuyển path và query string đến service.

```text
GET http://localhost:5000/api/payments/123
 → GET http://localhost:5003/payments/123
 → PaymentsController.GetById(123)
```

## Route nghiệp vụ cũ và mới

Các route trên cùng một hàng giữ HTTP method và dữ liệu yêu cầu hiện có. Khi tham số chuyển từ path sang query string, client truyền cùng giá trị qua tham số được ghi ở cột URL mới.

| HTTP method | URL cũ | URL mới |
| --- | --- | --- |
| GET, POST | `/api/trip/riders` | `/api/riders` |
| GET, PUT | `/api/trip/riders/{id}` | `/api/riders/{id}` |
| POST | `/api/trip/trips` | `/api/trips` |
| GET | `/api/trip/trips/{id}` | `/api/trips/{id}` |
| GET | `/api/trip/trips/rider/{riderId}` | `/api/trips?riderId={riderId}` |
| GET | `/api/trip/trips/driver/{driverId}` | `/api/trips?driverId={driverId}` |
| GET | `/api/trip/trips/status/{status}` | `/api/trips?status={status}` |
| POST | `/api/trip/trips/quote` | `/api/trip-quotes` |
| POST | `/api/trip/trips/{id}/{action}` | `/api/trips/{id}/{action}` |
| POST | `/api/matching/drivers` | `/api/drivers` |
| GET | `/api/matching/drivers/{id}` | `/api/drivers/{id}` |
| GET | `/api/matching/drivers/nearby?pickupLatitude=…&pickupLongitude=…` | `/api/drivers?pickupLatitude=…&pickupLongitude=…` |
| POST | `/api/matching/drivers/{id}/{location\|status}` | `/api/drivers/{id}/{location\|status}` |
| POST | `/api/matching/assignments` | `/api/assignments` |
| GET | `/api/matching/assignments/trip/{tripId}` | `/api/assignments?tripId={tripId}` |
| POST | `/api/matching/assignments/{id}/{accept\|reject}` | `/api/assignments/{id}/{accept\|reject}` |
| POST | `/api/matching/pricing/calculate` | `/api/price-calculations` |
| POST | `/api/matching/pricing/estimate` | `/api/price-estimates` |
| POST | `/api/payment/{payments\|refunds}` | `/api/{payments\|refunds}` |
| GET | `/api/payment/{payments\|refunds}/{id}` | `/api/{payments\|refunds}/{id}` |
| GET | `/api/payment/payments/trip/{tripId}` | `/api/payments?tripId={tripId}` |
| GET | `/api/payment/refunds/payment/{paymentId}` | `/api/refunds?paymentId={paymentId}` |
| GET | `/api/payment/payments/{id}/checkout` | `/api/payments/{id}/checkout` |
| POST | `/api/payment/payments/{id}/{process\|complete\|cancel\|confirm-cash}` | `/api/payments/{id}/{process\|complete\|cancel\|confirm-cash}` |
| POST | `/api/payment/refunds/{id}/{process\|complete}` | `/api/refunds/{id}/{process\|complete}` |
| GET | `/api/payment/payment-methods/active`, `/api/payment/payment-options` | `/api/payment-methods` |
| GET, POST, PUT | Các API tra cứu theo ID và quản trị danh mục `payment-methods`, `payment-options`, `payment-providers` | Đã gỡ cùng ba bảng danh mục |
| POST | `/api/payment/ledger-entries/payment` | `/api/payment-ledger-entries` |
| GET | `/api/payment/ledger-entries/payment/{paymentId}` | `/api/payment-ledger-entries?paymentId={paymentId}` |
| POST | `/api/payment/ledger-entries/refund` | `/api/refund-ledger-entries` |
| GET | `/api/payment/ledger-entries/refund/{refundId}` | `/api/refund-ledger-entries?refundId={refundId}` |

Trip actions qua Gateway gồm `confirm-quote`, `reject-quote`, `accept-driver`, `driver-arrived`, `start`, `dropoff`, `payment-failed`, `retry-payment`, `complete`, `cancel` và `no-driver`. Khi gọi `GET /api/trips`, truyền đúng một trong ba bộ lọc. Truy vấn tài xế gần đón khách tiếp tục nhận `radiusKm` và `limit`.

Sau `confirm-quote`, lấy đề xuất tự động qua `GET /api/assignments?tripId={id}`. Nếu tạo chuyến với `autoConfirmQuote: true` và gặp gián đoạn lúc gửi đề xuất, phản hồi tạo chuyến có `dispatchPending: true`. Gọi lại `confirm-quote` với ID đã nhận để gửi đề xuất.

`dropoff` nhận body tùy chọn chứa `paymentMethod`, mặc định là `CASH`. Trip kiểm tra phương thức được chọn qua `GET /payment-methods`. Nếu danh mục xác nhận phương thức chưa khả dụng, Trip trả `400` (mã `1011`) và giữ chuyến ở `IN_PROGRESS`. Khi chấp nhận trả khách, Trip lưu sự kiện để Payment mở checkout. Phản hồi `202 Accepted` có header `Location` trỏ đến `GET /api/trips/{id}/payment-retry`. Tra cứu ở đó để lấy `paymentId` và `checkoutUrl` khi có kết quả.

Sau khi Payment xác nhận thu, Trip tự chuyển sang `COMPLETED`. Dùng `GET /api/trips/{id}` để kiểm tra kết quả. Gọi lại `complete` trên chuyến đã đóng trả kết quả hoàn tất đã lưu.

Các alias nghiệp vụ cũ `/trip/…`, `/matching/…`, `/api/matching-pricing/…` và `/payment/…` chuyển theo cùng bảng. Cột URL mới mô tả URL công khai qua Gateway. Khi gọi trực tiếp service, dùng URL tương ứng đã bỏ `/api`.

## Mapping Gateway và Controller

Mẫu `/{**remainder}` khớp đường dẫn gốc của resource và các đường dẫn con. Các resource chỉ có một thao tác POST dùng predicate theo đúng path và method.

| YARP route ID | Cluster và service | Controller | Resource |
| --- | --- | --- | --- |
| `trips-route` | `trip-cluster` · Trip | `TripsController` | `/api/trips/{**remainder}` |
| `trip-quotes-route` | `trip-cluster` · Trip | `TripsController` | `POST /api/trip-quotes` |
| `riders-route` | `trip-cluster` · Trip | `RidersController` | `/api/riders/{**remainder}` |
| `drivers-route` | `matching-pricing-cluster` · MatchingPricing | `DriversController` | `/api/drivers/{**remainder}` |
| `assignments-route` | `matching-pricing-cluster` · MatchingPricing | `AssignmentsController` | `/api/assignments/{**remainder}` |
| `price-calculations-route`, `price-estimates-route` | `matching-pricing-cluster` · MatchingPricing | `PricingController` | `POST /api/price-calculations`, `POST /api/price-estimates` |
| `payments-route` | `payment-cluster` · Payment | `PaymentsController` | `/api/payments/{**remainder}` |
| `refunds-route` | `payment-cluster` · Payment | `RefundsController` | `/api/refunds/{**remainder}` |
| `payment-methods-route` | `payment-cluster` · Payment | `PaymentMethodsController` | `GET /api/payment-methods` |
| `payment-ledger-entries-route`, `refund-ledger-entries-route` | `payment-cluster` · Payment | `LedgerEntriesController` | `/api/payment-ledger-entries/{**remainder}`, `/api/refund-ledger-entries/{**remainder}` |

Nguồn cấu hình routing và các cluster. [ApiGateway/appsettings.json](../backend/src/Gateway/ApiGateway/appsettings.json)

## Health, OpenAPI và SePay

| URL cũ | URL mới |
| --- | --- |
| `GET /health` | `GET /api/health` trên Gateway. Khi kiểm tra từng service trực tiếp, dùng `GET /health`. |
| `GET /api/trip/health`, `GET /trip/health` | `GET /api/health/trips` |
| `GET /api/matching/health`, `GET /api/matching-pricing/health`, `GET /matching/health` | `GET /api/health/drivers` |
| `GET /api/payment/health`, `GET /payment/health` | `GET /api/health/payments` |
| `POST /api/payment/sepay/ipn` | `POST /api/payment-notifications/sepay` |
| `GET /api/payment/payments/{id}` từ form SePay cũ | `GET /api/payments/checkout-return` |

- Gateway phục vụ health của chính nó tại `/api/health`. Các route theo nhóm lần lượt chuyển tới `/health/trips`, `/health/drivers` và `/health/payments`.
- OpenAPI ở `/openapi/v1.json` trên từng service trong môi trường Development. Tài liệu liệt kê đường dẫn trực tiếp của service, ví dụ `/trips` và `/payment-notifications/sepay`.
- `sepay-ipn-route` chuyển `POST /api/payment-notifications/sepay` tới `POST /payment-notifications/sepay` trên Payment Service. IPN URL cấu hình trên SePay dùng địa chỉ và path công khai của Gateway.
- Checkout qua Gateway dùng `/api/payments/{id}/checkout` kèm Bearer. Form SePay trả trình duyệt về trang công khai `/api/payments/checkout-return`. Client dùng Bearer để đọc trạng thái qua `GET /api/payments/{id}`.
- Sau khi thu tiền, `operator` gọi `POST /api/payments/{id}/confirm-cash` qua Gateway. Payment cập nhật Trip bằng `POST /trips/{id}/mark-paid` với token service. Route công khai `/api/trips/{id}/mark-paid` trả `404`.

## Các file cập nhật

| Nhóm | File |
| --- | --- |
| Gateway | `ApiGateway/appsettings.json`, `ApiGateway/Program.cs` |
| Trip Presentation | `Program.cs`, `appsettings.json`, `TripsController.cs`, `RidersController.cs`, `Trip.Presentation.http` |
| MatchingPricing Presentation | `Program.cs`, `appsettings.json`, `PricingController.cs`, `DriversController.cs`, `AssignmentsController.cs`, `MatchingPricing.Presentation.http` |
| Payment Presentation | `Program.cs`, `appsettings.json`, `PaymentsController.cs`, `PaymentMethodsController.cs`, `RefundsController.cs`, `LedgerEntriesController.cs`, `SePayIpnController.cs`, `Payment.Presentation.http` |
| Convention đã bỏ | `Conventions/GlobalRoutePrefixConvention.cs` trong cả ba project Presentation |
| HTTP client nội bộ | `Payment.Infrastructure/Services/Trip/PaymentTripClient.cs` |
| Docker | `docker-compose.yml` |
| Integration test | `TripsControllerTests.cs`, `RidersControllerTests.cs`, `TripApiFactory.cs`, `PricingControllerTests.cs`, `DriversControllerTests.cs`, `AssignmentsControllerTests.cs`, `PaymentsControllerTests.cs`, `PaymentMethodsControllerTests.cs`, `RefundsControllerTests.cs`, `SePayIpnControllerTests.cs` |
| Postman | `postman/RideLite_Backend.postman_collection.json` |
| Tài liệu | `README.md`, `docs/HUONG_DAN_CAI_DAT.md`, `docs/BAO_CAO_DOI_CHIEU_YEU_CAU.md`, `docs/API-PRESERVE-PATH.md` |

Repo hiện có Gateway, ba service ASP.NET Core và Docker Compose. Phần rà soát HTTP client tìm thấy Payment gọi Trip để đọc cước và cập nhật trạng thái thanh toán. Frontend, Feign, Spring Security, Kubernetes và Ingress nằm ngoài source hiện có.

## Kết quả kiểm tra và tương thích

- Bộ test SQLite của Trip chuyển cách lưu `CreatedAt` trong fixture để kiểm tra được truy vấn sắp xếp theo thời gian.
- Khi triển khai, phát hành Gateway và ba service cùng đợt. Dùng `/health` cho probe gọi thẳng service và `/api/health` cho probe gọi Gateway. Nếu form cũ chưa gửi sang SePay, lấy lại form qua Gateway kèm Bearer. Với giao dịch đã gửi, URL chuyển hướng cũ có thể trả `401` và client có thể tra cứu qua `GET /api/payments/{id}` kèm Bearer.
- Truy vấn tài xế gần với dữ liệu `geography` có giá trị trả HTTP 500 ở cả Gateway và service trực tiếp vì Npgsql đang đọc trường này dưới dạng `string`. Truy vấn rỗng trả 200, và log xác nhận cả hai trường hợp đều đến đúng path MatchingPricing. [DriverRepository.cs](../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs)
