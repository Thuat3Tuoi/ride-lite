# Báo cáo đối chiếu RideLite với đề bài Kiến trúc phần mềm

**Ngày đối chiếu 02/12/2026 · Nhánh `main` · Phiên bản mã nguồn `4e67807`**

RideLite đã chạy được luồng đặt xe, tìm tài xế, trả khách và thu tiền mặt qua ba dịch vụ. **Phần còn thiếu lớn nhất trong luồng bắt buộc là ghi sổ khi đã thu hoặc hoàn tiền.** Trong lần chạy đối chiếu, một chuyến 37.881 đồng đã hoàn tất, Payment xác nhận thu thành công, nhưng truy vấn sổ cái trả về 0 bút toán. Nhóm có thể trình diễn luồng chuyến đi qua API. Để trình diễn toàn bộ kịch bản như đề bài, còn cần giao diện Rider/Driver và cơ chế xử lý khi giao tiếp giữa các dịch vụ bị gián đoạn.

Báo cáo dùng tên RideLite của dự án. Đề bài dùng tên SwiftRide. Các số mục và số trang dưới đây theo số **in ở chân trang** của PDF. Mục 1 cho phép chạy luồng đơn giản và liệt kê message broker, Outbox, observability là phần mở rộng. Mục 3.3 chấp nhận một công nghệ CSDL khi mỗi dịch vụ có database hoặc schema riêng. Mục 7 và 9.2 còn mô tả Saga và bồi thường trong kiến trúc đầy đủ. [Đề bài gốc](RideLite-KienTrucPhanMem.pdf)

## 1. Đối chiếu kiến trúc và nghiệp vụ

| Yêu cầu trong PDF | Kết quả | Hiện trạng và căn cứ |
|---|---|---|
| Tối đa ba dịch vụ nghiệp vụ, có Payment (§1, §2.4) | **Đạt** | Trip quản lý chuyến, MatchingPricing quản lý tài xế và giá, Payment quản lý thu/hoàn tiền và sổ cái. YARP là điểm vào, Keycloak cấp danh tính. Mỗi dịch vụ nghiệp vụ có project chạy và Dockerfile riêng. [Solution][sln] · [Compose][compose] |
| Database-per-service (§3.1, §3.3) | **Đạt theo phương án đề cho phép** | Một PostgreSQL/PostGIS chứa ba database nghiệp vụ: `ridelite_trip`, `ridelite_matching_pricing`, `ridelite_payment`. Các service dùng chuỗi kết nối riêng theo database và gọi HTTP khi cần dữ liệu của nhau. Compose dùng chung tài khoản DB nên mức cô lập quyền còn có thể cải thiện. [Khởi tạo CSDL][db] · [Compose][compose] |
| Rider App và Driver App (§2.2, §3.1) | **Chưa đạt ở tầng client** | Có Postman, hợp đồng API và xác thực theo vai trò. Trong repository chưa có ứng dụng để khách duyệt giá, tài xế nhận lời mời hay hai bên theo dõi chuyến. Phần kiểm tra nghiệp vụ phía server đã có trong controller, validator và State. [Postman][postman] · [API chuyến][trips] |
| YARP, JWT, rate-limit và gom dữ liệu màn hình (§3.1–3.2, §9.3) | **Một phần** | YARP định tuyến `/api` tới ba service. Gateway và service xác minh JWT Keycloak, service kiểm tra vai trò và quyền trên chuyến. Chưa có chính sách giới hạn tần suất hoặc endpoint tổng hợp dữ liệu Trip–Matching–Payment. Việc tách Rider BFF/Driver BFF là lựa chọn khi hai giao diện có nhu cầu khác nhau. [Gateway][gateway] · [Định tuyến][routes] · [JWT][jwt] · [Quyền tài nguyên][access] |
| Báo giá và quyết định của rider (§2.2 bước 1–4, §4) | **Đạt luồng API** | `POST /api/trip-quotes` xem trước. Khi tạo chuyến, Trip gọi MatchingPricing tính cước theo tọa độ, lưu giá máy chủ và mặc định trả `REQUESTED`. Rider gọi `confirm-quote` để bắt đầu gửi lời mời hoặc `reject-quote` để hủy. RideLite chọn tài xế lúc xác nhận giá. Đề mô tả việc tìm ứng viên từ bước báo giá. [Tạo chuyến][create] · [Client tính giá và điều phối][mpclient] · [API chuyến][trips] |
| Tìm tài xế gần nhất bằng truy vấn không gian (§2.2, §5.2) | **Một phần** | Có cột `geography(Point,4326)` và chỉ mục GiST. Repository tải các tài xế khả dụng có tọa độ bằng `ToListAsync`, rồi lọc độ mới, tính Haversine, sắp khoảng cách và lấy số lượng cần thiết trong .NET. Chọn đúng người gần trên dữ liệu thử, nhưng lượng dữ liệu phải tải tăng theo toàn bộ số tài xế khả dụng. [Truy vấn tài xế][drivers] · [Chỉ mục và schema][matchsql] |
| Tài xế từ chối, tìm người kế tiếp và dừng ở ngưỡng k (§4, tr. 5) | **Đạt** | Matching bỏ qua người đã mời, dừng khi hết ứng viên hoặc số lần từ chối lớn hơn k. Với `MaxRetries = 3`, có một đề xuất ban đầu và tối đa ba đề xuất tiếp theo. Lần chạy với năm ứng viên xác nhận đã dừng sau lượt từ chối thứ tư. [Xử lý từ chối][reject] · [Cấu hình Matching][matchingconfig] |
| State, đón/trả khách và đóng chuyến (§2.2 bước 5–8, §4, §5.1, §7) | **Đạt luồng chính** | Có 11 trạng thái. `DRIVER_ACCEPTED → DRIVER_ARRIVED → IN_PROGRESS` biểu diễn nhận chuyến, đến điểm đón và đã đón. `dropoff` lưu `DroppedOffAt` rồi chuyển sang `PAYMENT_PENDING`. Payment xác nhận thành công đưa Trip sang `PAID`, tài xế gọi `complete` để đóng. Các nhánh khác gồm `CANCELLED`, `NO_DRIVER_FOUND`, `PAYMENT_FAILED`. Việc đóng chuyến và trả tài xế về danh sách khả dụng là hai thao tác riêng trong bản hiện tại. [Trạng thái][states] · [Trip][tripentity] · [Đóng chuyến][complete] |
| Công thức giá và Strategy (§2.3, §5.2, §7) | **Đạt công thức và ba chiến lược; một phần trong luồng đặt xe** | Công thức `((cd × d + ct × t) × s + cm) × η × (1 + T)` được làm tròn tới đồng. Bộ test dùng cùng đầu vào và thu được 66.000 đồng cho Regular, 99.000 cho Surge, 52.800 cho Discounted. API `price-calculations` cho chọn chiến lược. Đường `Trip → price-estimates → PricingCalculator` luôn chọn Regular, phí phụ bằng 0, thuế 8%. [Công thức][formula] · [Test ba chiến lược][strategytests] · [Giá khi đặt xe][calc] |
| Tạo giao dịch và chống thu hai lần (§4, §5.3) | **Đạt cho luồng checkout đã kiểm tra** | Trip lưu mã lần thanh toán trước khi gọi Payment. Khi gửi lại `dropoff` ở trạng thái chờ, Trip dùng cùng khóa. Payment đối chiếu cước từ Trip và có chỉ mục unique cho khóa và checkout đang hoạt động. Khi gặp 409, Trip đọc lại giao dịch theo chuyến và đối chiếu phương thức, số tiền. Thử hai lần liên tiếp đều trả `paymentId = 1`. [Trả khách][dropoff] · [Client Payment][payclient] · [Schema Payment][paysql] |
| Thanh toán online và sự cố tạm thời (§2.2, §4, §5.3, §9.2) | **Một phần** | Có form checkout SePay Sandbox, kiểm tra khóa IPN, hóa đơn, số tiền và loại giao dịch. Không thấy trường lưu số thẻ/CVV trong mô hình Payment. Có timeout cho HTTP nghiệp vụ, có API thử lại. Chưa thấy bộ đếm, backoff và jitter cho lệnh thu tiền. Khi người dùng thử lại từ `PAYMENT_FAILED`, Trip tạo mã lần thanh toán mới. Khi Payment đã lưu thành công nhưng gọi Trip lỗi, cần gửi lại xác nhận để đồng bộ. **Chưa kiểm chứng một giao dịch do SePay Sandbox thực sự gửi IPN** trong kỳ đối chiếu này. [Checkout][sepay] · [IPN][ipn] · [Retry][retry] · [Trip][tripentity] · [Xác nhận thu][settle] |
| Ghi sổ kép, hoàn tiền và đối soát (§2.2 bước 7, §3.3, §5.3) | **Một phần** | Có mô hình bút toán gồm tài khoản Nợ, Có, số tiền, mã tham chiếu. Có API ghi sổ riêng và kiểm soát số tiền được hoàn bằng transaction Serializable. Tuy nhiên, xác nhận thu hoặc hoàn thành hồ sơ hoàn chưa tự tạo bút toán. `EntryRef` chỉ có index thường. `CompleteRefund` nhận mã tham chiếu do bên gọi truyền vào; chưa có bằng chứng Payment gửi yêu cầu hoàn online đến nhà cung cấp. [Bút toán][ledger] · [Thu tiền][settle] · [Hoàn tiền][refundrepo] · [Xác nhận hoàn][refunddone] · [DDL][paysql] |

## 2. Đối chiếu SOLID, mẫu thiết kế và yêu cầu chất lượng

| Tiêu chí | Kết quả và bằng chứng |
|---|---|
| SRP và DIP (§6.1, §6.5) | **Đạt ở các ca khảo sát.** Công thức giá nằm ngoài repository. Handler tạo chuyến phụ thuộc abstraction về lưu trữ, giá và điều phối. DI nối các abstraction với client HTTP tại điểm khởi động. [Công thức][formula] · [CreateTripHandler][create] · [Đăng ký Trip][tripprogram] |
| OCP và LSP (§6.2–6.3) | **Có bằng chứng cho ba chiến lược hiện có.** Factory nhận tập `IPricingStrategy` qua DI. Có thể thêm implementation và đăng ký thêm phương thức, giữ nguyên các lớp tính giá cũ. Validator giới hạn đầu vào không âm; các test kiểm tra từng mức giá. Nên thêm một bộ test hợp đồng chạy cùng tập dữ liệu hợp lệ, gồm giá trị 0, cho mọi strategy để phát hiện implementation mới vi phạm hậu điều kiện giá không âm. [Factory giá][factory] · [Validator][priceval] · [Test chiến lược][strategytests] |
| ISP (§6.4) | **Một phần so với ví dụ trong đề.** Trip tách interface tính giá và điều phối. Tuy nhiên `ITripRepository` chứa cả truy vấn, thêm, lưu và tải lại. Có thể tách phần đọc khi một query handler chỉ cần đọc. [Client và interface được dùng][mpclient] · [ITripRepository][triprepo] |
| State, Strategy, Repository, Factory (§5, §7) | **Đạt State, Strategy, Repository; Factory khác vị trí minh họa.** Trip chọn đối tượng trạng thái qua `TripStateFactory`; Matching chọn Strategy qua factory; các service có repository. Đề minh họa Factory tạo `PaymentMethod` (Card/Wallet). Payment hiện dùng mã phương thức, kiểm tra trong handler và chọn nhánh Cash/SePay. Nếu cần trình bày đúng trường hợp Payment, có thể tách handler theo phương thức và resolve qua factory. [Factory trạng thái][statefactory] · [Factory giá][factory] · [Mã phương thức][methods] · [Tạo Payment][createpay] |
| Tổ chức mã, nền tảng .NET và kiểm thử (§8–8.1) | **Đạt nền tảng đề xuất.** Ba service có Domain, Application, Infrastructure và Presentation, tách command/query handler. Có ASP.NET Core .NET 10, EF Core/Npgsql, YARP, Dockerfile và Compose. Chín project xUnit dùng cả fake tự viết và WebApplicationFactory. Moq là công cụ gợi ý. Kết quả chạy và giới hạn của bộ test nằm ở mục 3. [Solution][sln] · [Compose][compose] · [Test host Trip][testhost] |
| Trade-off và nhất quán (§9.1–9.2) | **Một phần.** Ba database cho phép từng service quản lý schema riêng. Dùng chung một PostgreSQL giảm công vận hành cho đồ án nhưng cùng chịu ảnh hưởng khi máy chủ DB dừng. HTTP cho phản hồi ngay, đồng thời làm chuyến phụ thuộc dịch vụ kế tiếp. Ví dụ, Payment commit trước khi gọi `mark-paid`; trong khoảng gián đoạn, Payment và Trip có thể hiển thị hai trạng thái khác nhau. [Compose][compose] · [Xác nhận thu][settle] |
| Bảo vệ thông tin nhạy cảm (§9.3) | **Một phần.** Các service xác minh token, dùng Client Credentials cho gọi nội bộ; `.env` được Git bỏ qua. Compose có giá trị mật khẩu DB dự phòng và cấu hình service có chuỗi kết nối chứa mật khẩu. Nhánh lỗi SMTP ghi địa chỉ email người nhận. Nên lấy mật khẩu từ cấu hình triển khai và che định danh cá nhân trong log lỗi. [JWT][jwt] · [Compose][compose] · [Cấu hình Matching][matchingconfig] · [Log SMTP][smtp] |
| Domain event, Observer/Pub-Sub, Saga và Outbox (§3.1, §5.1, §5.3, §7, §9.2) | **Chưa có luồng sự kiện và bồi thường như mô hình đầy đủ.** Luồng đang chạy dùng HTTP. Chưa thấy nơi phát/nhận `TripAccepted`, `RideCompleted`, `PaymentSettled` qua broker, bảng Outbox và worker, consumer chống trùng, DLQ hay quy trình Saga có bước bồi thường. Đề cho phép triển khai broker và Outbox ở giai đoạn mở rộng. [Luồng điều phối][mpclient] · [Xác nhận thu][settle] · [Compose][compose] |
| Observability (§1, §8, §9.3) | **Chưa đạt phần mở rộng.** Có health endpoint và log lỗi. Chưa thấy cấu hình OpenTelemetry, collector/exporter, dashboard nghiệp vụ hoặc bài kiểm tra theo dõi cùng một trace qua các service. [Gateway][gateway] · [Khởi động Trip][tripprogram] · [Compose][compose] |

## 3. Kết quả kiểm chứng ngày 02/12/2026

**Bộ test.** Từ thư mục `backend`, chạy `dotnet test --solution RideLite.slnx --output Detailed` bằng SDK 10.0.403. Kết quả **469 đạt, 0 lỗi, 0 bỏ qua**, trên chín project Domain/Application/Integration. Các API test chạy với SQLite trong bộ nhớ, có thay thế danh tính hoặc dịch vụ gọi ngoài. Vì vậy, phần kiểm chứng liên dịch vụ dưới đây dùng một môi trường HTTP riêng. [Danh sách project][sln] · [Test host Trip][testhost] · [Test host Payment][paytesthost]

**Luồng HTTP.** Dùng bản build Debug của checkout, YARP, ba dịch vụ, PostgreSQL/PostGIS và Keycloak cục bộ. Cổng, volume và dữ liệu được tạo riêng. Realm thử có thêm tài khoản rider, driver, operator và một client lấy token phục vụ kiểm thử. Lần chạy kiểm tra token thực từ Keycloak và lời gọi giữa các service. Màn hình đăng nhập PKCE của người dùng và kết nối SePay bên ngoài chưa được chạy trong phép thử này.

| Tình huống | Kết quả quan sát qua Gateway |
|---|---|
| Danh tính và báo giá | `GET /api/auth/me` trả 401 khi thiếu token, 200 với token của từng vai trò. Rider gọi `POST /api/trip-quotes` nhận 37.881 đồng. Tạo chuyến với cùng tọa độ lưu đúng số tiền này ở `REQUESTED`. |
| Từ chối giá | Chuyến 1 gọi `reject-quote` trả 200 và `CANCELLED`. |
| Nhận chuyến và thu tiền mặt | Chuyến 2 xác nhận giá, tài xế nhận lời mời, báo đến, đón và trả khách. Hai lần `dropoff` đều trả `PAYMENT_PENDING` và cùng `paymentId = 1`. Operator xác nhận tiền mặt, Payment trả `Succeeded`. Đọc lại chuyến thấy `PAID`; tài xế gọi `complete` nhận `COMPLETED`. |
| Sổ cái sau thu và hoàn | Sau khi thu, `GET /api/payment-ledger-entries?paymentId=1` trả 200 và danh sách rỗng. Tạo hồ sơ hoàn 10.000 đồng, chuyển `Pending → Processing → Succeeded` với mã biên nhận thử. `GET /api/refund-ledger-entries?refundId=1` cũng trả 200 và danh sách rỗng. Đây là hoàn tiền được ghi nhận trong hệ thống thử. |
| Khả dụng sau khi hoàn tất | Đọc lại tài xế 1 vẫn thấy `busy`. Khi chỉ có tài xế này, chuyến 3 xác nhận giá và nhận `NO_DRIVER_FOUND`. Hiện có API cập nhật trạng thái thủ công. |
| Ngưỡng từ chối k | Tạo thêm năm tài xế khả dụng với khoảng cách tăng dần. Chuyến 4 lần lượt mời tài xế 2, 3, 4, 5. Operator ghi nhận bốn lượt từ chối. Chuyến kết thúc `NO_DRIVER_FOUND` dù tài xế 6 vẫn khả dụng. Kết quả khớp điều kiện “vượt k” với k = 3. |

### Kiểm chứng bổ sung SePay Sandbox và hoàn tiền

Lần chạy bổ sung ngày 02/12/2026 dùng bản triển khai sau `b6d9a48`, database PostGIS riêng và JWT do Keycloak cấp. IPN Sandbox được bật với `SECRET_KEY`; URL công khai chuyển yêu cầu qua YARP đến Payment.

| Nghiệp vụ | Kết quả |
|---|---|
| Thanh toán thẻ Sandbox | Checkout của RideLite tạo hóa đơn `RID-77ce183b82ac4dfca75e90060ea3404e`. SePay ghi nhận đơn `SP-TEST-DV643AA7-6B0FCD7B50326` ở `CAPTURED` với 37.881 VND. Lúc 14:50:11 (UTC+7), SePay gửi `ORDER_PAID` qua URL công khai. Payment 2 lưu `Succeeded`, mã IPN `trans-6b0fcdb052c6c` và ID bản ghi giao dịch `feb179f1-ee24-11f1-8895-0afffe87053b`. API tra cứu SePay trả cùng ID bản ghi, cước và tiền tệ. Trip 2 trả `paymentId=2`, cước 37.881 VND và chuyển sang `PAID`, sau đó `COMPLETED` khi tài xế đóng chuyến. |
| Gửi lại IPN | Phát lại hai lần payload `ORDER_PAID` đã nhận. Cả hai lần trả HTTP 200. Payment giữ nguyên mã và thời điểm thu. Sổ cái giữ đúng một bút toán `PAYMENT:2` trị giá 37.881 VND. |
| Hoàn tiền mặt | Trên dữ liệu thử, operator ghi nhận biên nhận `CASH-REFUND-AUDIT-20261202-01` cho khoản hoàn 10.000 VND của Payment 1. Hồ sơ 1 trả `Succeeded`, lưu nguồn `OperatorCashReceipt` và danh tính operator. Lần xác nhận lặp vẫn giữ một bút toán đảo `REFUND:1`. Biên nhận thuộc ca kiểm thử, tiền mặt thực tế chưa được giao. |
| Hoàn thẻ Sandbox | API void trả HTTP 500. Tra cứu lại đơn vẫn `CAPTURED` với một giao dịch `PAYMENT` đã được duyệt. API đối soát của RideLite trả `409`, hồ sơ 2 giữ `Processing`, mã hoàn để trống và sổ hoàn có 0 bút toán. Chưa có xác nhận giao dịch đảo từ SePay. |

[IPN Cổng thanh toán SePay](https://developer.sepay.vn/vi/cong-thanh-toan/IPN) · [API void thẻ](https://developer.sepay.vn/vi/cong-thanh-toan/API/giao-dich/huy-giao-dich)

### Kiểm chứng bổ sung truy vấn tài xế và chiến lược giá

Lần chạy ngày 02/12/2026 dùng Gateway, Keycloak, PostgreSQL 17 và PostGIS 3.5 trên môi trường thử riêng. Database MatchingPricing có 60.009 tài xế. Trong lần `EXPLAIN (ANALYZE, BUFFERS)` cho bán kính 10 km, loại tài xế ID 1 và lấy tối đa một người, PostgreSQL dùng chỉ mục `IX_drivers_Location`. Index scan trả 4 ứng viên sau bộ lọc. Top-N sort lấy đúng một người là ID 2. Truy vấn dùng 106 shared buffer hits và chạy trong 5,229 ms. [Truy vấn tài xế][drivers] · [Tài liệu PostGIS](https://postgis.net/docs/ST_DWithin.html)

Với hai tài xế đủ điều kiện, Gateway trả ID 1 rồi ID 2 theo khoảng cách. Giảm bán kính xuống 150 m chỉ còn ID 1. Trong luồng điều phối, gửi lại yêu cầu từ chối của ID 1 vẫn chỉ tạo một lời mời cho ID 2. Khi ID 2 từ chối, chuyến chuyển `NO_DRIVER_FOUND`. Nhóm dữ liệu ngoài bán kính, vị trí cũ hoặc thiếu thời điểm cập nhật và tài xế `busy`/`offline` đều bị loại khỏi kết quả.

| Chiến lược | Tài xế đủ điều kiện lúc báo giá | `POST /api/trip-quotes` | Cước Payment thu và ghi sổ |
|---|---:|---:|---:|
| `Regular` | 2 | 37.881 VND | 37.881 VND |
| `Surge` | 1 | 56.821 VND | 56.821 VND |
| `Discounted` | 5 | 30.305 VND | 30.305 VND |

Cả ba ca dùng cùng tọa độ và đều đổi nguồn cung sau khi tạo chuyến. Báo giá mới chuyển sang chiến lược khác, còn lần xác nhận dùng cước và phương thức đã lưu. Ba chuyến chuyển `COMPLETED` sau khi xác nhận thu tiền mặt trên dữ liệu thử. Một lần tạo chuyến bằng mức giá xem trước đã thay đổi trả `409` mã `1015`. Sau migration, bản ghi cũ vẫn có cước 42.001 VND và trường phương thức để trống. Trip ghi phương thức cho các báo giá mới.

### Kiểm chứng bổ sung cấu hình và quyền vận hành

Ngày 02/12/2026, Compose khởi động từ volume PostgreSQL mới với mật khẩu riêng cho quản trị, Trip, MatchingPricing và Payment. Luồng qua Gateway tạo rider, cập nhật vị trí tài xế, đặt chuyến, thu tiền mặt và hoàn thử. Cả ba service ghi dữ liệu bằng tài khoản runtime được cấp từ biến môi trường. Compose báo lỗi cấu hình khi bỏ mật khẩu bắt buộc. [Cấu hình Compose][compose] · [Cấp quyền PostgreSQL](../docker/postgres/configure-roles.sh)

Trên volume thử, mỗi role thao tác được bảng của mình và bị PostgreSQL từ chối khi kết nối sang năm database khác. Kiểm tra bao gồm hai database nghiệp vụ còn lại, hai database mặc định và một database tạo thêm. Role runtime bị từ chối khi tạo bảng, tạo bảng tạm hay đọc lịch sử migration. Bảng và sequence do tài khoản quản trị tạo sau đó vẫn dùng được từ role tương ứng. Kiểm tra lại trên volume dự án cho cùng kết quả với bốn database đích. Sau khi sao lưu volume dự án, đã đổi mật khẩu quản trị cũ và xác nhận PostgreSQL chấp nhận mật khẩu mới, từ chối mật khẩu cũ. Cổng PostgreSQL của dự án bind trên `127.0.0.1`. [Quy tắc truy cập PostgreSQL](../docker/postgres/pg_hba.conf)

Máy chủ SMTP thử trả lỗi `550` chứa email, token và số thẻ mẫu. Log Payment chỉ ghi loại lỗi `SmtpCommandException`. Quét log của sáu container thử cũng không tìm thấy JWT hoặc secret đã cấp cho lần chạy. [Nhánh log SMTP][smtp] · [Test SMTP](../backend/tests/Payment.Integration.Tests/Infrastructure/SmtpEmailSenderTests.cs)

## 4. Giải pháp đề xuất và tiêu chí nghiệm thu

Các việc dưới đây được xếp theo ảnh hưởng đến chuyến đi và khả năng chứng minh yêu cầu trước giảng viên. Mỗi dòng là một thay đổi có thể nghiệm thu riêng.

| Ưu tiên | Việc cần làm | Khi nào có thể ghi nhận đạt |
|---|---|---|
| **1 · Ghi sổ thu và hoàn** | Trong Payment, lưu thay đổi trạng thái và bút toán bằng **cùng một transaction**. Lấy số tiền từ giao dịch đã đối chiếu. Dùng hai tài khoản Nợ/Có khác nhau và ràng buộc unique theo tham chiếu nghiệp vụ. Trước khi thêm unique, rà soát bản ghi trùng và đối soát giao dịch cũ thiếu bút toán. | Thu 37.881 đồng sinh một bút toán cân bằng đúng 37.881 đồng. Hoàn 10.000 đồng sinh một bút toán đảo chiều 10.000 đồng. Gửi lại xác nhận vẫn chỉ có một bút toán cho mỗi nghiệp vụ. Nếu ghi sổ lỗi, transaction hoàn tác cả cập nhật trạng thái. |
| **1 · Retry và đồng bộ Payment–Trip** | Lưu số lần thử, thời điểm thử tiếp và kết quả lần cuối. Dùng lại khóa cho cùng ý định thu khi timeout hoặc chưa biết kết quả. Đối chiếu giao dịch hiện có trước khi mở lần thanh toán mới. Retry có giới hạn với backoff và jitter cho lỗi tạm thời; khi hết lượt, giữ trạng thái chờ xử lý. Lưu việc cần đồng bộ `mark-paid` để tiến trình nền tiếp tục sau khi Trip phục hồi. | Ngắt kết nối lần lượt trước và sau khi Payment lưu, sau đó khôi phục. Cả hai trường hợp đều hội tụ về cùng một giao dịch và một bút toán. Lỗi nghiệp vụ dừng ngay; lỗi tạm thời dừng đúng ngưỡng đã cấu hình và có thể tra cứu. |
| **1 · Hoàn tất vòng đời tài xế** | Thống nhất khi nào tài xế sẵn sàng nhận cuốc mới. Nếu nhóm chọn sau khi đóng chuyến, Trip báo Matching theo `tripId`, Matching kiểm tra tài xế còn gắn với chuyến đó rồi chuyển `busy → available`. Nếu cần tài xế chủ động bật lại, hiển thị lựa chọn này trong Driver App. | Cùng một tài xế hoàn thành chuyến A và nhận được lời mời chuyến B theo quy tắc đã chọn. Gửi lại thông báo của A không làm thay đổi trạng thái của tài xế đang chạy B. |
| **1 · Kiểm chứng thanh toán online và hoàn thực tế** | Đã đối chiếu checkout thẻ và IPN trực tiếp từ Sandbox. Đã thử ghi nhận biên nhận operator cho hoàn tiền mặt. Hồ sơ hoàn thẻ đang chờ xác nhận giao dịch đảo từ SePay. Xem kết quả từng luồng ở mục 3. | Ghi nhận hoàn online thành công khi SePay cung cấp giao dịch đảo đã duyệt và khớp số tiền, đơn cùng giao dịch gốc. Đối với hoàn tiền mặt thực tế, đối chiếu biên nhận với khoản tiền operator đã giao. |
| **2 · Truy vấn tài xế và áp dụng chiến lược giá** | Đã triển khai lọc và sắp xếp trong PostGIS, loại người đã được mời khi điều phối lại, chọn chiến lược theo nguồn cung và lưu phương thức với cước chuyến. | Đã kiểm chứng GiST trên 60.009 tài xế, điều phối sau từ chối và ba chuyến thu đúng giá đã duyệt. Xem các số liệu ở mục 3. |
| **2 · Giao diện và Gateway** | Dựng màn Rider để báo giá, duyệt/hủy, chọn phương thức và xem kết quả; màn Driver để nhận/từ chối, đến điểm đón, bắt đầu và trả khách. Bổ sung API lấy lời mời của tài xế từ danh tính đăng nhập vì API hiện cần biết `tripId`. Gom dữ liệu cần cho màn chi tiết với kiểm tra quyền từng tài nguyên. Đặt giới hạn tần suất theo người dùng/route ở YARP. | Hai tài khoản hoàn thành một chuyến qua UI mà không nhập ID thủ công. Mỗi vai trò chỉ xem đúng dữ liệu được phép. Vượt ngưỡng cấu hình nhận 429, màn chi tiết hiển thị trạng thái chuyến và thanh toán nhất quán. |
| **2 · Cấu hình và bảo mật vận hành** | Đã bỏ mật khẩu mặc định khỏi các file hiện hành, cấp ba tài khoản runtime riêng và chuyển cấu hình DB sang biến môi trường. SMTP chỉ ghi loại lỗi. | Đã kiểm chứng khởi động bằng secret cấp riêng, quyền truy cập PostgreSQL và log SMTP với dữ liệu thử. Xem kết quả ở mục 3. |
| **3 · Kiến trúc sự kiện và quan sát** | Khi triển khai mô hình đầy đủ, ghi domain event và dữ liệu trong cùng transaction Outbox. Worker phát qua RabbitMQ/MassTransit, consumer lưu message ID để chống lặp, chuyển lỗi quá ngưỡng sang DLQ. Xác định bước bồi thường của Saga, ví dụ hoàn khoản đã thu khi buộc phải đảo giao dịch. Truyền trace context qua HTTP/message và gắn OpenTelemetry. | Dừng broker rồi khởi động lại vẫn giao được event. Phát lặp không tạo thêm bút toán. Saga có thể chạy lại bước bồi thường an toàn. Từ một chuyến có thể xem trace qua ba dịch vụ, tỉ lệ đặt thành công, thời gian matching, độ trễ API, tỉ lệ lỗi thanh toán và độ dài hàng đợi. |

[sln]: ../backend/RideLite.slnx
[compose]: ../docker-compose.yml
[db]: ../docker/init-db/init.sh
[matchsql]: ../docker/init-db/02-matching.sql
[paysql]: ../docker/init-db/03-payment.sql
[postman]: ../postman/RideLite_Backend.postman_collection.json
[gateway]: ../backend/src/Gateway/ApiGateway/Program.cs
[routes]: ../backend/src/Gateway/ApiGateway/appsettings.json
[jwt]: ../backend/src/BuildingBlocks/RideLite.Security/Authentication/RideLiteAuthentication.cs
[access]: ../backend/src/BuildingBlocks/RideLite.Security/Authorization/RideLiteAccess.cs
[trips]: ../backend/src/Services/Trip/Trip.Presentation/Controllers/TripsController.cs
[tripprogram]: ../backend/src/Services/Trip/Trip.Presentation/Program.cs
[create]: ../backend/src/Services/Trip/Trip.Application/Features/Trip/Commands/CreateTrip/CreateTripHandler.cs
[mpclient]: ../backend/src/Services/Trip/Trip.Infrastructure/Services/Pricing/MatchingPricingClient.cs
[drivers]: ../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Data/Repositories/DriverRepository.cs
[reject]: ../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Assignment/Commands/RejectAssignment/RejectAssignmentHandler.cs
[matchingconfig]: ../backend/src/Services/MatchingPricing/MatchingPricing.Presentation/appsettings.json
[states]: ../backend/src/Services/Trip/Trip.Domain/Enumerators/TripStatus.cs
[tripentity]: ../backend/src/Services/Trip/Trip.Domain/Entities/Trip.cs
[complete]: ../backend/src/Services/Trip/Trip.Application/Features/Trip/Commands/CompleteTrip/CompleteTripHandler.cs
[formula]: ../backend/src/Services/MatchingPricing/MatchingPricing.Domain/Pricing/PriceFormula.cs
[strategytests]: ../backend/tests/MatchingPricing.Application.Tests/Features/Pricing/PricingStrategyTests.cs
[calc]: ../backend/src/Services/MatchingPricing/MatchingPricing.Infrastructure/Services/Pricing/PricingCalculator.cs
[dropoff]: ../backend/src/Services/Trip/Trip.Application/Features/Trip/Commands/DropOffTrip/DropOffTripHandler.cs
[payclient]: ../backend/src/Services/Trip/Trip.Infrastructure/Services/Payment/TripPaymentClient.cs
[sepay]: ../backend/src/Services/Payment/Payment.Presentation/Checkout/SePayCheckoutForm.cs
[ipn]: ../backend/src/Services/Payment/Payment.Presentation/Controllers/SePayIpnController.cs
[retry]: ../backend/src/Services/Trip/Trip.Application/Features/Trip/Commands/RetryTripPayment/RetryTripPaymentHandler.cs
[settle]: ../backend/src/Services/Payment/Payment.Application/Features/Checkout/CheckoutSettlement.cs
[ledger]: ../backend/src/Services/Payment/Payment.Domain/Entities/LedgerEntry.cs
[refundrepo]: ../backend/src/Services/Payment/Payment.Infrastructure/Data/Repositories/RefundRepository.cs
[refunddone]: ../backend/src/Services/Payment/Payment.Application/Features/Refund/Commands/CompleteRefund/CompleteRefundHandler.cs
[factory]: ../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Pricing/Factory/PricingStrategyFactory.cs
[priceval]: ../backend/src/Services/MatchingPricing/MatchingPricing.Application/Features/Pricing/Queries/CalculatePrice/CalculatePriceQueryValidator.cs
[triprepo]: ../backend/src/Services/Trip/Trip.Application/Abstractions/Data/ITripRepository.cs
[statefactory]: ../backend/src/Services/Trip/Trip.Domain/States/TripStateFactory.cs
[methods]: ../backend/src/Services/Payment/Payment.Domain/Enumerators/PaymentMethodCodes.cs
[createpay]: ../backend/src/Services/Payment/Payment.Application/Features/Payment/Commands/CreatePayment/CreatePaymentHandler.cs
[testhost]: ../backend/tests/Trip.Integration.Tests/Infrastructure/TripApiFactory.cs
[paytesthost]: ../backend/tests/Payment.Integration.Tests/Infrastructure/PaymentApiFactory.cs
[smtp]: ../backend/src/Services/Payment/Payment.Infrastructure/Services/Email/SmtpEmailSender.cs
