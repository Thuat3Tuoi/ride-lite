# Kiến trúc RideLite và vòng đời chuyến

## §3.1 · Sơ đồ kiến trúc logic

Rider, Driver và nhân viên vận hành dùng API qua Gateway. Keycloak cấp access token. Gateway kiểm tra JWT, giới hạn tần suất và gom dữ liệu cho API tổng quan chuyến. Mỗi dịch vụ kiểm tra quyền của người gọi trên tài nguyên mình quản lý.

```mermaid
flowchart TB
    users["Rider · Driver · Nhân viên vận hành"]
    auth["Keycloak"]
    gw["API Gateway · YARP"]
    users -->|"Đăng nhập OIDC"| auth
    users -->|"HTTP + JWT"| gw
    gw --> trip["Trip"]
    gw --> match["MatchingPricing"]
    gw --> pay["Payment"]

    trip -->|"Báo giá, điều phối, giải phóng tài xế"| match
    match -->|"Đọc chuyến, báo nhận chuyến hoặc hết tài xế"| trip
    trip -->|"Tra phương thức khả dụng"| pay
    pay -->|"Đọc cước, đồng bộ kết quả thu qua API khi cần"| trip

    subgraph pg["Cùng một instance PostgreSQL"]
        tdb[("ridelite_trip")]
        mdb[("ridelite_matching_pricing · PostGIS")]
        pdb[("ridelite_payment")]
    end
    trip --> tdb
    match --> mdb
    pay --> pdb

    mq{{"RabbitMQ"}}
    trip <-.-> mq
    match <-.-> mq
    pay <-.-> mq
    sepay["SePay Sandbox"]
    users -->|"Thanh toán online"| sepay
    sepay -->|"IPN xác nhận giao dịch"| gw
    pay -->|"Tra cứu giao dịch khi xác nhận void"| sepay
```

Nét liền giữa các dịch vụ là lời gọi HTTP. Nét đứt là luồng sự kiện. Mỗi service ghi nghiệp vụ và Outbox trong cùng transaction. Worker phát sự kiện lên RabbitMQ, consumer dùng Inbox để xử lý giao lặp. Ví dụ, Trip phát `trip.payment-requested`, Payment ghi khoản thu và phát `payment.settled`, rồi Trip đóng chuyến. Dữ liệu có thể cập nhật lệch thời điểm giữa các service. [Cấu hình triển khai](../docker-compose.yml) · [Danh mục sự kiện](../backend/src/BuildingBlocks/RideLite.Messaging/RideEvent.cs)

## §4 · Lưu đồ vòng đời chuyến

Tên viết hoa trùng với trạng thái trong Trip. Các nút hình thoi thể hiện quyết định nghiệp vụ.

```mermaid
flowchart TD
    start(["Rider đặt xe"]) --> requested["REQUESTED · Lưu chuyến"]
    requested --> quote{"Kết quả báo giá?"}
    quote -->|"Lỗi tạm thời sau 3 lần gọi"| pending["Chờ lấy lại giá trên cùng chuyến"]
    pending -->|"retry-quote"| quote
    quote -->|"Bị từ chối cố định"| cancelled["CANCELLED"]
    quote -->|"Có giá"| review{"Rider xác nhận?"}
    review -->|"Từ chối"| cancelled
    review -->|"Đồng ý"| search["SEARCHING_DRIVER"]
    search --> dispatch{"Kết quả điều phối?"}
    dispatch -->|"Lỗi tạm thời sau 3 lần gọi"| wait["Chờ gọi lại confirm-quote"]
    wait --> search
    dispatch -->|"Bị từ chối cố định"| cancelled
    dispatch -->|"Hết ứng viên hoặc hết lượt thử"| none["NO_DRIVER_FOUND"]
    dispatch -->|"Mời tài xế gần nhất"| offer{"Phản hồi lời mời?"}
    offer -->|"Từ chối hoặc hết hạn"| search
    offer -->|"Nhận chuyến"| accepted["DRIVER_ACCEPTED"]
    accepted -->|"Đến điểm đón"| arrived["DRIVER_ARRIVED"]
    arrived -->|"Đón khách"| moving["IN_PROGRESS"]
    moving -->|"Trả khách, gửi yêu cầu thu"| payment["PAYMENT_PENDING"]
    payment -->|"Đang chờ thu hoặc giao lại cùng yêu cầu"| payment
    payment -->|"Payment từ chối mở checkout"| failed["PAYMENT_FAILED"]
    failed -->|"Chủ động mở lần thanh toán mới"| payment
    payment -->|"Đã xác nhận thu đúng cước"| done["COMPLETED"]
    failed -->|"Nhận xác nhận thu hợp lệ đến muộn"| done
```

- Nếu Rider chọn tự xác nhận, Trip so giá và phương thức kỳ vọng khi được cung cấp. Khi có chênh lệch, chuyến giữ `REQUESTED` để Rider xem lại giá. Một yêu cầu báo giá độc lập qua `/api/trip-quotes` không tạo chuyến.
- Trip cho phép hủy từ `REQUESTED`, `SEARCHING_DRIVER`, `DRIVER_ACCEPTED`, `DRIVER_ARRIVED` và `IN_PROGRESS`. Nếu đã có tài xế, cả thao tác hủy và thao tác trả khách đều lưu yêu cầu giải phóng tài xế cùng transaction. Matching kiểm tra mã chuyến tài xế đang chạy khi nhận yêu cầu. Matching mặc định mời một lượt đầu và tối đa ba lượt tiếp theo.
- Khi lấy giá hoặc bắt đầu điều phối, HTTP `400` từ Matching dừng ngay. Trip đã lưu chuyển sang `CANCELLED` do `SYSTEM`, API trả `409` với mã `1019` và `tripId`. HTTP `503` được thử lại với backoff và jitter, tối đa ba lần gọi cho mỗi thao tác. Mỗi lần điều phối dùng cùng mã chuyến.
- Tiền mặt chờ nhân viên xác nhận thu. SePay chờ IPN hợp lệ. Khi mở lại checkout đang chờ, Trip dùng cùng `PaymentAttemptId`. Khi checkout trước đã bị từ chối, lần thanh toán mới có ID riêng. Trạng thái `PAID` của dữ liệu cũ có thể chuyển sang `COMPLETED` khi khớp khoản thu.
- Nếu xác nhận thu đúng cước đến sau khi chuyến đã `CANCELLED` hoặc `NO_DRIVER_FOUND` và Trip chưa ghi nhận thanh toán, Trip mở hồ sơ bồi thường. Payment tạo khoản hoàn, phát kết quả để Trip kết thúc hồ sơ sau khi xác nhận hoàn. [Xử lý sự kiện của Trip](../backend/src/Services/Trip/Trip.Infrastructure/Services/Messaging/TripEventHandler.cs)

Các chuyển trạng thái và điều kiện kết thúc nằm trong [các lớp State của Trip](../backend/src/Services/Trip/Trip.Domain/States/) và [logic điều phối lời mời](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Assignment/AssignmentDispatch.cs).
