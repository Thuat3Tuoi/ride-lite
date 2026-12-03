# Kịch bản demo RideLite từ đặt xe đến thanh toán

Mai đặt xe tại chợ Bến Thành. Minh nhận chuyến, đến điểm đón, chở Mai đến điểm hẹn ở Bình Thạnh rồi trả khách. Chạy câu chuyện này **hai lần, mỗi lần tạo một chuyến mới**. Ở chuyến A, Minh thu đủ tiền mặt. Ở chuyến B, Mai chưa giao tiền, operator hủy khoản thu và ghi nhận lý do. Cuối mỗi chuyến, kiểm tra cả trạng thái Trip, trạng thái Payment và sổ cái.

## Chuẩn bị trong Postman

- Import [collection RideLite](../postman/RideLite_Backend.postman_collection.json). Dùng `{{baseUrl}} = http://localhost:5000`. Các đường dẫn dưới đây nối sau `{{baseUrl}}` và đều đi qua Gateway.
- Chuẩn bị ba token cho Rider, Driver và operator. Trước mỗi bước, đặt `accessToken` của collection theo vai trò trong bảng. `GET /api/auth/me` cho biết vai trò và ID gắn với token. Nếu mới tạo môi trường, dùng operator tạo hồ sơ Rider/Driver rồi gắn ID vào thuộc tính `rider_id` và `driver_id` của tài khoản Keycloak. [Hướng dẫn tạo tài khoản và lấy JWT](HUONG_DAN_CAI_DAT.md#cấu-hình-jwt-cho-api-gateway)
- Đặt `riderId` và `driverId` trong Postman bằng ID của Mai và Minh. Để Minh nhận được lời mời khi demo, dùng khu vực chỉ có Minh đang khả dụng. Bằng token Driver, gửi `POST /api/drivers/{{driverId}}/location` với `{"latitude":10.7725,"longitude":106.6980}`, sau đó gửi `POST /api/drivers/{{driverId}}/status` với `{"status":"available"}`.

## Phần chung cho cả hai chuyến

| Bước | Ai thao tác | Request | Kết quả cần quan sát |
|---|---|---|---|
| 1. Đặt xe | Rider | `POST /api/trips` với body bên dưới | HTTP `201`, chuyến ở `REQUESTED`. Lưu `id` vào `tripId`. Đọc `cost` và `pricingMethod` để báo giá cho Mai. |
| 2. Đồng ý giá | Rider | `POST /api/trips/{{tripId}}/confirm-quote` | Chuyến sang `SEARCHING_DRIVER`. Matching tìm tài xế khả dụng gần điểm đón. |
| 3. Xem và nhận lời mời | Driver | `GET /api/assignments/me`, chọn dòng có đúng `tripId`, lưu `id` vào `assignmentId`. Gửi `POST /api/assignments/{{assignmentId}}/accept` với body trống. | Lời mời sang `ACCEPTED`. Đọc `GET /api/trips/{{tripId}}` thấy `DRIVER_ACCEPTED`. Lời mời mặc định hết hạn sau 30 giây. |
| 4. Đến điểm đón | Driver | `POST /api/trips/{{tripId}}/driver-arrived` | `DRIVER_ARRIVED`. Minh đã đến chỗ Mai. |
| 5. Đón khách và bắt đầu đi | Driver | `POST /api/trips/{{tripId}}/start` | `IN_PROGRESS`. |
| 6. Trả khách | Driver | `POST /api/trips/{{tripId}}/dropoff` với `{"paymentMethod":"CASH"}` | HTTP `202`, chuyến sang `PAYMENT_PENDING`. Trip đã ghi thời điểm trả khách và gửi yêu cầu mở khoản thu. |
| 7. Mở khoản thu để kiểm tra | Rider | `GET /api/trips/{{tripId}}/payment-retry`. Khi có `paymentId`, lưu vào biến cùng tên rồi gọi `GET /api/payments/{{paymentId}}`. | Payment ở `Pending`, số tiền `amount` bằng `cost` đã báo. Nếu `paymentId` còn trống, chờ 1–2 giây rồi gọi lại GET vì Payment nhận yêu cầu qua RabbitMQ. |

**Body đặt xe ở bước 1**. Trong Postman, chọn **Body → raw → JSON**. Biến `riderId` có giá trị số.

```json
{
  "riderId": {{riderId}},
  "pickupAddress": "Chợ Bến Thành",
  "pickupLatitude": 10.7725,
  "pickupLongitude": 106.6980,
  "dropoffAddress": "Điểm hẹn Bình Thạnh",
  "dropoffLatitude": 10.7950,
  "dropoffLongitude": 106.7218
}
```

Nếu bước 1 trả `quotePending: true`, dùng Rider gọi `POST /api/trips/{{tripId}}/retry-quote` sau khi Matching hoạt động và xem giá trước khi xác nhận. Nếu bước 2 trả `NO_DRIVER_FOUND`, kiểm tra lại vị trí và trạng thái tài xế rồi tạo chuyến mới.

## Chuyến A · Thu tiền thành công

Mai trả đủ số tiền đã báo. Sau khi Minh báo đã nhận tiền, operator xác nhận khoản thu.

| Ai thao tác | Request | Kết quả cần quan sát |
|---|---|---|
| Operator | `POST /api/payments/{{paymentId}}/confirm-cash`, body trống | HTTP `200`, Payment sang `Succeeded`, có `paidAt` và mã biên nhận `providerTransactionId`. |
| Rider | `GET /api/trips/{{tripId}}` | Trip tự sang `COMPLETED`, có `completedAt` và đúng `paymentId`. Nếu còn `PAYMENT_PENDING`, chờ ngắn rồi đọc lại. |
| Operator | `GET /api/payment-ledger-entries?paymentId={{paymentId}}` | Một bút toán thu đúng cước, ghi Nợ `CASH_CLEARING`, Có `TRIP_REVENUE`. |

## Chuyến B · Không thu được tiền

Dùng lại phần chung từ bước 1 cho một chuyến mới. Nếu dùng lại Minh, đợi `GET /api/drivers/{{driverId}}` trả `available` sau chuyến A. Thay `tripId`, `assignmentId` và `paymentId` bằng ID mới. Khi đã trả khách, Minh báo rằng Mai chưa giao tiền.

| Ai thao tác | Request | Kết quả cần quan sát |
|---|---|---|
| Operator | `POST /api/payments/{{paymentId}}/cancel`, body trống | Payment trả `Canceled`. Đọc chuyến lúc này vẫn thấy `PAYMENT_PENDING`. Nếu dùng request **4.7 Cancel Payment** có sẵn trong collection, đặt `cancelPaymentId` bằng ID khoản thu của chuyến B. |
| Operator | `POST /api/trips/{{tripId}}/payment-failed` với `{"reason":"Khách chưa giao tiền mặt khi kết thúc chuyến."}` | HTTP `200`, Trip sang `PAYMENT_FAILED`, trường `failureReason` chứa lý do vừa gửi. Có thể tạo request này trong Postman và dùng cùng Bearer token của operator. |
| Rider | `GET /api/trips/{{tripId}}` và `GET /api/payments/{{paymentId}}` | Chuyến ở `PAYMENT_FAILED`, khoản thu ở `Canceled` và `paidAt` trống. |
| Operator | `GET /api/payment-ledger-entries?paymentId={{paymentId}}` | Trả mảng rỗng `[]`. Sổ cái chưa ghi doanh thu cho khoản thu này. |

**Nếu muốn trình diễn khách thanh toán lại**, giữ nguyên `tripId`. Rider gọi `POST /api/trips/{{tripId}}/retry-payment`, rồi đọc `GET /api/trips/{{tripId}}/payment-retry` đến khi có `paymentId` mới. Khi khách giao tiền, operator xác nhận khoản thu mới theo chuyến A. Khoản thu cũ vẫn giữ `Canceled`.

## Biến thể thất bại tự động khi Payment từ chối mở thanh toán thẻ

Biến thể này minh họa sự kiện `payment.checkout-rejected` do Payment tự phát. Điều kiện demo là **bộ Docker Compose thử riêng**, với Payment đang hoạt động và `GET /api/payment-methods` chỉ có `CASH`. Lỗi xảy ra tại RideLite trước khi có giao dịch gửi đến SePay.

1. Với một chuyến mới, thực hiện bước 1–5 đến `IN_PROGRESS`.
2. Trong thư mục Compose của bộ demo, chạy `docker compose stop payment-service`. Driver trả khách bằng `POST /api/trips/{{tripId}}/dropoff` với `{"paymentMethod":"CARD"}`. Trip lưu yêu cầu chờ kiểm tra và trả `202 / PAYMENT_PENDING`.
3. Chạy `docker compose start payment-service`. Payment nhận sự kiện qua RabbitMQ, kiểm tra cấu hình và từ chối mở checkout thẻ. Rider đọc lại `GET /api/trips/{{tripId}}` đến khi thấy `PAYMENT_FAILED`.
4. Rider gọi `GET /api/trips/{{tripId}}/payment-retry`. Kết quả có `paymentId: null`, `retry.status: "Rejected"` và `retry.lastErrorCode: 1013`. Operator gọi `GET /api/payments?tripId={{tripId}}` nhận `404` vì Payment chưa tạo giao dịch cho chuyến này.

## Kết quả đã chạy qua Gateway ngày 03/12/2026

| Lần demo | Kết quả quan sát trên bộ dữ liệu thử |
|---|---|
| Chuyến 1, thu đủ tiền | Khoản thu 1 thành công, chuyến `COMPLETED`. Sổ cái có đúng một bút toán **65.740 đồng**. |
| Chuyến 2, khách chưa trả | Khoản thu 2 chuyển `Canceled`, chuyến chuyển `PAYMENT_FAILED` sau khi operator ghi nhận lý do. Khoản thu 2 có **0 bút toán**. Khi thử lại trên cùng chuyến, khoản thu 3 thu thành công **65.740 đồng**. |
| Chuyến 3, Payment từ chối mở checkout thẻ | Trip tự chuyển `PAYMENT_FAILED`, trạng thái thử là `Rejected`, mã `1013`. Tra cứu Payment theo chuyến trả `404`. |

ID và số tiền trong bảng là kết quả của lần chạy này. Khi demo, lấy ID và cước từ phản hồi của chuyến đang thực hiện.
