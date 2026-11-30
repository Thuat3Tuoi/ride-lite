# BÁO CÁO ĐỐI CHIẾU KIẾN TRÚC VÀ ĐÁNH GIÁ THIẾU SÓT ĐỒ ÁN RIDELITE

> **Dự án**: RideLite - Nền tảng chia sẻ chuyến đi quy mô nhỏ (Microservices Architecture)  
> **Môn học**: Kiến trúc Phần mềm (KTPM) - Đại học Sài Gòn (SGU)  
> **Tài liệu căn cứ đối chiếu**: [RideLite-KienTrucPhanMem.pdf](file:///run/media/thuatdv/16AAC624AAC5FFEB/SGU/Nam4/Ki_1/T2-Chieu-KTPM/ride-lite/docs/RideLite-KienTrucPhanMem.pdf) (11 trang)  
> **Nền tảng công nghệ**: .NET 10.0, C# 14, PostgreSQL (PostGIS), YARP API Gateway, Docker Compose  
> **Thời điểm cập nhật phần Payment** 30/11/2026
>
> **Tình trạng kiểm thử hiện tại** 463 test đạt trên 9 dự án xUnit.

---

## 1. TỔNG QUAN ĐÁNH GIÁ (EXECUTIVE SUMMARY)

Dự án **RideLite** đã đạt được nền tảng rất vững chắc về cấu trúc phần mềm, tuân thủ xuất sắc các nguyên lý thiết kế Clean Architecture, CQRS và các mẫu thiết kế GoF bắt buộc.

Tuy nhiên, khi đối chiếu sát sao từng trang và từng mục trong tài liệu đặc tả môn học `RideLite-KienTrucPhanMem.pdf`, hệ thống vẫn còn một số khoảng trống (gaps) quan trọng cần bổ sung để hoàn tất chu trình vận hành khép kín (end-to-end), đặc biệt là khâu **giao tiếp liên dịch vụ**, **máy trạng thái liên kết thanh toán**, và **bảo mật tại API Gateway**.

### Lưu ý quan trọng từ tài liệu môn học (Trang 3 & 5 PDF):
1. *"Trong bài tập lớn này chúng ta sẽ có **3 dịch vụ cốt lõi**. Chúng ta có thể chạy một luồng đơn giản; **message broker, Outbox và observability là phần mở rộng**."*
2. *"Trong Bài tập lớn này, **chấp nhận sinh viên dùng cùng một loại CSDL nhưng tách schema/database theo service được xem là hợp lệ**."*

---

## 2. BẢNG MA TRẬN ĐỐI CHIẾU CHI TIẾT

| STT | Nhóm yêu cầu trong PDF | Đặc tả trong tài liệu PDF | Hiện trạng trong Source Code | Đánh giá | Mức độ ưu tiên bổ sung |
| :-: | :--- | :--- | :--- | :---: | :---: |
| **1** | **Mô hình Kiến trúc tổng thể** | Microservices Architecture, tối đa 3 core services + API Gateway, Database-per-Service | 3 Services (`Trip`, `MatchingPricing`, `Payment`) + 1 `ApiGateway` (YARP) + 3 PostgreSQL độc lập | <span style="color:green">**ĐẠT**</span> | Đã hoàn thành |
| **2** | **Cấu trúc mã nguồn dịch vụ** | Clean Architecture (Domain, Application, Infrastructure, Presentation), CQRS | Tuân thủ 100% cho cả 3 Services; phân tách rõ ràng Command/Query/Handler/DTO | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **3** | **State Pattern (Vòng đời Trip)** | Quản lý state machine: Requested $\rightarrow$ DriverAccepted $\rightarrow$ EnRoute $\rightarrow$ PickedUp $\rightarrow$ DroppedOff $\rightarrow$ PaymentPending $\rightarrow$ Paid | Triển khai đầy đủ 10 trạng thái: `SEARCHING_DRIVER`, `DRIVER_ACCEPTED`, `DRIVER_ARRIVED`, `IN_PROGRESS`, `PAYMENT_PENDING`, `PAID`, `PAYMENT_FAILED`, `COMPLETED`, `CANCELLED`, `NO_DRIVER_FOUND` kèm State Pattern + Factory | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **4** | **Strategy Pattern** | Tính giá linh hoạt theo nhiều chiến lược (Regular, Surge, Promo/Discount) | `IPricingStrategy` với 3 chiến lược: `Regular`, `Surge`, `Discounted` | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **5** | **Công thức tính giá chuẩn** | $p = ((c_d \cdot d + c_t \cdot t) \cdot s + c_m) \cdot \eta \cdot (1 + T)$ | Đã cài đặt chuẩn xác 100% trong `PriceFormula.cs` và 3 Strategy | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **6** | **Factory Pattern** | Khởi tạo đối tượng/State tập trung | `TripStateFactory` (Trip States) + `PricingStrategyFactory` (Pricing) + Static Entity Factories | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **7** | **Giao tiếp liên dịch vụ (Inter-service)** | Trip gọi MatchingPricing và kích hoạt thu tiền sau khi trả khách | Payment gọi Trip để lấy cước và xác nhận đã thu tiền. Client khởi tạo thanh toán sau trả khách. Trip dùng bộ tính giá nội bộ. | <span style="color:orange">**ĐẠT MỘT PHẦN**</span> | 🔴 **Rất cao (Cốt lõi)** |
| **8** | **Cơ chế đề xuất tài xế ($k$ lần thử)** | Nếu tài xế từ chối và $\le k$ lần $\rightarrow$ tìm tài xế khác; nếu $> k$ lần $\rightarrow$ không thành công | Sau đề xuất đầu tiên, MatchingPricing đếm lượt từ chối và tự đề xuất tài xế khả dụng gần nhất chưa được mời. Khi vượt $k$ hoặc hết ứng viên, Trip chuyển sang `NO_DRIVER_FOUND`. | <span style="color:green">**ĐẠT**</span> | Đã hoàn thành |
| **9** | **Bước duyệt báo giá (Quote confirmation)** | Rider xem giá ước tính; Rider đồng ý $\rightarrow$ tìm tài xế, Rider từ chối $\rightarrow$ hủy | Trạng thái khởi tạo `REQUESTED`, API xem trước giá (`POST /trips/quote`), Rider đồng ý (`POST /trips/{id}/confirm-quote` $\rightarrow$ `SEARCHING_DRIVER`), Rider từ chối (`POST /trips/{id}/reject-quote` $\rightarrow$ `CANCELLED`) | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **10** | **API Gateway (YARP)** | Định tuyến, xác thực JWT, rate-limit, aggregation | Đã định tuyến Reverse Proxy YARP; **chưa có** xác thực JWT, rate-limit và aggregation | <span style="color:orange">**ĐẠT MỘT PHẦN**</span> | 🟡 **Trung bình** |
| **11** | **Cơ sở dữ liệu & Polyglot** | Đề xuất: SQL Server (Trip), MongoDB (Matching), PostgreSQL (Payment) | Dùng 3 CSDL PostgreSQL riêng biệt (`ridelite_trip`, `ridelite_matching_pricing`, `ridelite_payment`) | <span style="color:green">**ĐẠT (Ngoại lệ)**</span> | Hợp lệ theo ghi chú trang 5 |
| **12** | **Nghiệp vụ Payment & Idempotency** | Xử lý thanh toán, sổ cái double-entry, hoàn tiền, idempotency key chống trừ tiền 2 lần | Tiền mặt và SePay Sandbox, idempotency và kiểm tra số dư hoàn. Hồ sơ hoàn tiền và bút toán qua API riêng. | <span style="color:orange">**ĐẠT MỘT PHẦN**</span> | Chưa xác minh Sandbox trực tiếp, hoàn tiền và ghi sổ tự động còn thiếu |
| **13** | **Message Broker (RabbitMQ)** | Truyền sự kiện bất đồng bộ qua MassTransit (`TripAccepted`, `RideCompleted`, `PaymentSettled`) | Chưa tích hợp RabbitMQ và MassTransit (PDF ghi nhận là phần mở rộng) | <span style="color:blue">**CHƯA CÓ (Mở rộng)**</span> | 🟢 **Thấp (Điểm thưởng)** |
| **14** | **Transactional Outbox & Saga** | Đảm bảo tính nhất quán dữ liệu và sự kiện; xử lý hoàn tiền bồi thường phân tán | Chưa cài đặt Outbox Pattern và Saga điều phối | <span style="color:blue">**CHƯA CÓ (Mở rộng)**</span> | 🟢 **Thấp (Điểm thưởng)** |
| **15** | **Khả năng quan sát (Observability)** | OpenTelemetry (log, metric, distributed trace), `CorrelationId` | Chưa tích hợp OpenTelemetry SDK | <span style="color:blue">**CHƯA CÓ (Mở rộng)**</span> | 🟢 **Thấp (Điểm thưởng)** |
| **16** | **Container & DevOps** | Dockerfile từng service, `docker-compose.yml` khởi chạy 1 lệnh duy nhất | Có Dockerfile multi-stage cho 3 services + Gateway; `docker-compose.yml` tích hợp Postgres PostGIS & Mailpit | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **17** | **Kiểm thử tự động** | Unit Tests, Integration Tests (xUnit + Moq) | 463 test đạt (xUnit + WebApplicationFactory + SQLite in-memory) | <span style="color:green">**ĐẠT XUẤT SẮC**</span> | Đã hoàn thành |
| **18** | **Ứng dụng Client (Presentation)** | Rider App (Mobile/Web), Driver App (Mobile) | Chưa có UI (chỉ có Postman Collections và Backend API) | <span style="color:blue">**CHƯA CÓ (Client UI)**</span> | Tùy yêu cầu môn học |

---

## 3. PHÂN TÍCH CHI TIẾT CÁC ĐIỂM CÒN THIẾU

### 3.1. Thiếu sót cốt lõi 1: Giao tiếp liên dịch vụ (Inter-service Communication)
* Client gọi `dropoff` để chuyển chuyến sang `PAYMENT_PENDING`, sau đó chọn phương thức và gọi `POST /api/payments`.
* Payment đọc trạng thái và cước từ Trip Service. Khi đã xác nhận thu tiền mặt hoặc nhận IPN SePay hợp lệ, Payment gọi `mark-paid` trên Trip Service. Client gọi `complete` sau khi chuyến ở trạng thái `PAID` và có ID thanh toán hợp lệ. [PaymentTripClient.cs](../backend/src/Services/Payment/Payment.Infrastructure/Services/Trip/PaymentTripClient.cs)
* Trip vẫn tính cước bằng bộ tính giá Haversine nội bộ. Client tạo đề xuất tài xế đầu tiên qua MatchingPricing. Từ đó, MatchingPricing tự điều phối việc thử lại và cập nhật trạng thái chuyến qua Trip.

### 3.2. Vòng đời chuyến đi và các trạng thái Thanh toán [ĐÃ HOÀN THÀNH ✅]
* **Yêu cầu theo đề tài**:
  Theo máy trạng thái trang 6 và Listing 6 trang 8 của PDF:
  ```
  Requested -> DriverAccepted -> EnRoute -> PickedUp -> DroppedOff -> PaymentPending -> Paid
  (Nhánh kết thúc: Cancelled / Failed; Nhánh thanh toán lỗi: Thanh toán lỗi / chờ xử lý)
  ```
* **Hiện trạng sau khi hoàn thiện**:
  - Đã mở rộng enum `TripStatus` bổ sung: `PAYMENT_PENDING` (chờ thanh toán), `PAID` (đã thanh toán thành công), và `PAYMENT_FAILED` (thanh toán lỗi, chờ xử lý/thử lại).
  - Triển khai 3 lớp trạng thái mới: `PaymentPendingTripState`, `PaidTripState`, `PaymentFailedTripState` tích hợp trọn vẹn vào `TripStateFactory` (Flyweight singleton cache).
  - Thêm các hành vi hợp lệ: `DropOff(trip)`, `MarkPaymentSuccessful(trip, paymentId)`, `MarkPaymentFailed(trip, reason)`, `RetryPayment(trip)`.
  - Có các action `dropoff`, `payment-failed`, `retry-payment` và `complete` tại `POST /api/trips/{id}/{action}`. Payment gọi trực tiếp action `mark-paid` trên Trip Service.
  - Sinh migration EF Core `AddTripPaymentLifecycleStates` và cập nhật script database Docker.
  - Test kiểm tra chuyến chỉ hoàn tất sau khi xác nhận thanh toán. Gửi lại xác nhận với cùng ID sau khi chuyến hoàn tất vẫn thành công.

### 3.3. Bước duyệt báo giá chuyến đi (Quote confirmation) [ĐÃ HOÀN THÀNH ✅]
* **Yêu cầu theo đề tài**:
  Theo kịch bản đặt xe trong PDF (Trang 6 và Mục 4.1):
  Rider gửi thông tin lộ trình để xem báo giá ước tính; khi hệ thống trả về giá, Rider có thể đồng ý để hệ thống bắt đầu tìm tài xế (`SEARCHING_DRIVER`) hoặc từ chối để hủy chuyến đi (`CANCELLED`).
* **Hiện trạng sau khi hoàn thiện**:
  - Bổ sung trạng thái `REQUESTED` vào `TripStatus` và thiết lập lớp trạng thái `RequestedTripState` trong State Pattern.
  - Khi tạo chuyến đi qua `POST /trips`, cuốc xe khởi tạo ở trạng thái `REQUESTED` kèm thời gian hết hạn báo giá và giá ước tính.
  - Endpoint `POST /trips/quote`: Cung cấp tính năng xem trước báo giá cho Rider mà không cần tạo cuốc trước.
  - Endpoint `POST /trips/{id}/confirm-quote`: Rider xác nhận báo giá $\rightarrow$ Chuyển trạng thái sang `SEARCHING_DRIVER` và lưu audit `QuoteConfirmedAt`.
  - Endpoint `POST /trips/{id}/reject-quote`: Rider từ chối báo giá $\rightarrow$ Chuyển trạng thái sang `CANCELLED` kèm lý do từ chối.
  - Sinh migration EF Core `AddTripQuoteConfirmationLifecycle` và cập nhật cơ sở dữ liệu.
  - Có test cho tạo chuyến, xác nhận báo giá và từ chối báo giá.

### 3.4. Logic thử lại gán tài xế tối đa $k$ lần

- Sau khi xác nhận báo giá, client tạo đề xuất đầu tiên bằng `POST /api/assignments`. Mỗi lần tài xế gọi `POST /api/assignments/{id}/reject`, MatchingPricing lưu trạng thái `REJECTED` và đếm số đề xuất đã bị từ chối của chuyến. Client xem đề xuất kế tiếp qua `GET /api/assignments?tripId={id}`.
- Nếu số lượt từ chối còn $\le k$, MatchingPricing chọn tài xế khả dụng gần điểm đón nhất trong bán kính 10 km, bỏ qua các tài xế đã nhận đề xuất. Nếu số lượt từ chối $> k$ hoặc hết ứng viên, MatchingPricing yêu cầu Trip chuyển chuyến sang `NO_DRIVER_FOUND`. [RejectAssignmentHandler.cs](../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Assignment/Commands/RejectAssignment/RejectAssignmentHandler.cs)
- `DriverMatching:MaxRetries` mặc định là 3. Giá trị này tương ứng với tối đa bốn đề xuất khi tất cả tài xế từ chối. Tài xế gọi `POST /api/assignments/{id}/accept` để nhận chuyến và MatchingPricing cập nhật Trip sang `DRIVER_ACCEPTED`. Có thể đặt `DriverMatching__MaxRetries` qua biến môi trường của MatchingPricing.

### 3.5. Thiếu sót 4: Tính năng Bảo mật & Rate Limiting tại API Gateway
* **Vấn đề**:
  Mục 3.1 & 3.2 của PDF quy định API Gateway phải đảm nhận: **Định tuyến (Routing)**, **Xác thực (JWT)**, **Rate Limiting**, và **Aggregation**.
* **Đối chiếu mã nguồn**:
  - `ApiGateway/Program.cs` hiện tại chỉ có `AddReverseProxy()`.
  - Chưa có cấu hình `Authentication` với JWT Bearer.
  - Chưa có middleware Rate Limiter (`AddRateLimiter`).
  - Chưa chuyển tiếp context định danh người dùng (`X-User-Id`, `X-User-Role`) từ Gateway vào các service downstream.

### 3.6. Thiếu sót 5: Phần mở rộng (RabbitMQ, Outbox, OpenTelemetry)
* **Message Broker (RabbitMQ qua MassTransit)**: Hiện chưa được cài đặt. Hệ thống chưa thể phát các sự kiện bất đồng bộ như `TripAcceptedIntegrationEvent`, `RideCompletedIntegrationEvent`, `PaymentSettledIntegrationEvent`.
* **Transactional Outbox**: Chưa có bảng `OutboxMessages` để đảm bảo lưu dữ liệu và phát sự kiện trong cùng 1 transaction ACID.
* **OpenTelemetry Tracing**: Chưa có thư viện theo dõi phân tán và chưa truyền `X-Correlation-Id` giữa các lời gọi HTTP.

### 3.7. Thiếu sót 6: Tầng Client UI (Presentation)
* Tài liệu vẽ sơ đồ gồm `Rider App (Mobile/Web)` và `Driver App (Mobile)`. Hiện tại dự án chỉ có Backend API được kiểm thử thông qua 9 dự án Unit/Integration Test và Postman Collections. Nếu giảng viên yêu cầu có giao diện người dùng trực quan thì dự án chưa có.

---

## 4. LỘ TRÌNH ĐỀ XUẤT NÂNG CẤP (ACTIONABLE ROADMAP)

Để đưa đồ án từ mức **Khá - Tốt (8.5/10)** lên mức **Xuất sắc hoàn hảo (10/10)**, khuyến nghị triển khai theo 3 giai đoạn:

```mermaid
flowchart TD
    subgraph Phase1["GIAI ĐOẠN 1: Hoàn thiện luồng Cốt lõi (Bắt buộc để chạy thông suốt)"]
        A1["1. Nối HTTP Client: Trip gọi MatchingPricing (Tính giá chuẩn)"]
        A2["2. Tích hợp giao diện chọn phương thức và xem kết quả thanh toán"]
        A3["3. Bổ sung trạng thái PaymentPending & Paid [HOÀN THÀNH ✅]"]
        A4["4. Cài đặt bộ đếm k lần từ chối của tài xế [HOÀN THÀNH ✅]"]
        A1 --> A2 --> A3 --> A4
    end

    subgraph Phase2["GIAI ĐOẠN 2: Bảo mật & Hoàn thiện Gateway"]
        B1["5. Tích hợp JWT Bearer Authentication trên ApiGateway"]
        B2["6. Bật Rate Limiting Middleware trên ApiGateway"]
        B3["7. Chuyển tiếp Header X-User-Id, X-User-Role vào các Service"]
        B1 --> B2 --> B3
    end

    subgraph Phase3["GIAI ĐOẠN 3: Phần mở rộng & Điểm thưởng (Bonus 10/10)"]
        C1["8. Thêm RabbitMQ container vào docker-compose.yml"]
        C2["9. Tích hợp MassTransit phát sự kiện miền bất đồng bộ"]
        C3["10. Cài đặt Transactional Outbox Pattern"]
        C4["11. Tích hợp OpenTelemetry & Correlation-Id"]
        C1 --> C2 --> C3 --> C4
    end

    Phase1 --> Phase2 --> Phase3
```

### Chi tiết hành động Giai đoạn 1 (Khuyên làm ngay):
1. **Thay thế Dummy Pricing trong Trip Service**:
   - Sử dụng `HttpClient` hoặc thư viện **Refit** trong `Trip.Infrastructure` để gọi endpoint `POST http://matching-pricing-service:5002/price-calculations`.
   - Lấy đúng giá tính từ Strategy Pattern của `MatchingPricing Service` gán vào chuyến đi.
2. **Tích hợp giao diện thanh toán** theo [luồng API trong README](../README.md#7-thanh-toán-tiền-mặt-và-sepay-payment-gateway-sandbox).
3. **Hoàn thiện vận hành Payment** bằng giao dịch thực nghiệm trên Sandbox, hoàn tiền qua cổng và ghi sổ tự động.

---

## 5. KẾT LUẬN

Payment và Trip phối hợp qua HTTP để thu cước và cập nhật trạng thái chuyến. MatchingPricing và Trip phối hợp để thử lại khi tài xế từ chối hoặc ghi nhận kết quả ghép chuyến. Các phần còn thiếu gồm tính cước qua MatchingPricing, giao diện người dùng, xác thực Gateway và tự động hóa hoàn tiền, ghi sổ.
