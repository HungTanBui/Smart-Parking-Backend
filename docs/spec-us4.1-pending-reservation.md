# Đặc tả Kỹ thuật (Technical Specification) - US-4.1: Tạm giữ chỗ 15 phút (Pending Reservation)

## 1. Mục tiêu (Objective)
- Triển khai API cho phép khách hàng (Customer - vai trò `User`) tạo yêu cầu giữ chỗ trước một vị trí đỗ xe (`ParkingSlot`) tại một bãi đỗ cụ thể (`ParkingLot`).
- Slot được chuyển sang trạng thái tạm giữ (`SlotStatus.Reserved`), ngăn chặn tình trạng xung đột hoặc người khác tranh chấp đặt cùng một ô (Anti-race condition / Concurrency conflict - US-4.2).
- Khởi động bộ đếm ngược 15 phút (`HoldExpiresAt = CreatedAtUtc.AddMinutes(15)`). Trong 15 phút này, người dùng hoàn tất **thanh toán 100% tiền bãi đỗ** cho toàn bộ khung giờ đặt chỗ trước (`startTime` đến `endTime`) qua cổng VNPay (thay vì cơ chế cọc).
- Real-time Đồng bộ: Phát sự kiện qua **SignalR** (`SlotStatusChanged`) để màn hình 2D/3D Map của toàn bộ client cập nhật màu ô đỗ thành Reserved ngay lập tức.
- Hệ thống chạy tác vụ nền (Background Worker / HostedService) tự động quét và thu hồi (expire) các Pending Reservation đã quá 15 phút mà chưa thanh toán, trả ô đỗ về lại trạng thái `Available` và broadcast SignalR.

---

## 2. Tiêu chuẩn HTTP Status Codes & JSON Payload (Tuân thủ nghiêm ngặt)

### 2.1. Bảng quy chuẩn HTTP Status Codes (Chỉ sử dụng 8 mã được phép)
| Status Code | Ý nghĩa | Khi nào sử dụng |
| --- | --- | --- |
| **200 OK** | Thành công | GET chi tiết đặt chỗ, GET active reservation, PATCH hủy đặt chỗ |
| **201 Created** | Tạo thành công | POST `/api/v1/reservations/pending` tạo mới đặt chỗ |
| **204 No Content** | Thành công, không có body | DELETE thành công (nếu có xóa đặt chỗ) |
| **400 Bad Request** | Request không hợp lệ / Vi phạm nghiệp vụ | Thiếu field, sai format, validation thất bại, hoặc vi phạm business rule (ô đỗ không khả dụng `SLOT_NOT_AVAILABLE`, hoặc đang có reservation pending `ACTIVE_RESERVATION_EXISTS`). Tuyệt đối không dùng 409 hay 422. |
| **401 Unauthorized** | Chưa xác thực | Chưa login, token hết hạn hoặc token không hợp lệ |
| **403 Forbidden** | Không có quyền | Đã login nhưng truy cập reservation của người khác mà không có quyền Staff/Manager/Admin |
| **404 Not Found** | Không tìm thấy | ID không tồn tại (`RESERVATION_NOT_FOUND`, `SLOT_NOT_FOUND`, `LOT_NOT_FOUND`) |
| **500 Internal Server Error** | Lỗi server | Exception không mong muốn, lỗi xử lý backend |

### 2.2. Tiêu chuẩn JSON Slimming (Ngắn gọn, không thừa thãi)
- Không trả về các trường dư thừa: `rowVersion`, `deletedAt`, `updatedAt`, `userId` (caller đã biết userId của mình), hoặc các object lồng nhau không dùng.
- Envelope thành công: `{ "success": true, "message": "...", "data": { ... }, "errors": null }`
- Envelope lỗi: `{ "success": false, "message": "...", "errorCode": "...", "errors": null }`

---

## 3. Kiến trúc & Vị trí phân bổ (Clean Architecture)
Dựa theo phân tích hệ thống, chức năng Reservation thuộc phạm vi quản lý của **Parking Service** (`SmartParking.Parking.*`):
- **Phù hợp Domain**: `ParkingSlot` và `ParkingLot` thuộc `SmartParking.Parking.Domain`. `ParkingSlot` đã có sẵn các trường `SlotStatus.Reserved`, `ReservedByUserId`, `ReservedUntil`, hàm `MarkAsReserved()`, `MarkAsAvailable()`.
- **Phù hợp Real-time**: SignalR Hub `/hubs/parking` nằm tại `Parking.API`. Khi tạo Pending Reservation hoặc khi hết hạn 15 phút, cập nhật trạng thái ô đỗ và gửi broadcast SignalR tức thời mà không cần giao tiếp liên service.
- **Tối ưu chi phí & hiệu năng**: Không cần tạo thêm microservice mới, tận dụng cơ sở dữ liệu `SmartParking_Parking`.

---

## 3. Thiết kế Cơ sở Dữ liệu & Domain (Entities & Persistence)

### 3.1. Entity `Reservation`
Tạo mới trong `SmartParking.Parking.Domain.Entities.Reservation`:
- `Id`: `Guid` (Primary Key)
- `ReservationCode`: `string` (Mã đặt chỗ người dùng, định dạng `RES-YYYYMMDD-XXXXXX`, e.g., `RES-20261104-582910`)
- `ParkingLotId`: `Guid` (Foreign Key -> `ParkingLot`)
- `FloorId`: `Guid` (Foreign Key -> `ParkingFloor`)
- `ZoneId`: `Guid` (Foreign Key -> `ParkingZone`)
- `SlotId`: `Guid` (Foreign Key -> `ParkingSlot`)
- `SlotCode`: `string` (Snapshot mã ô đỗ, ví dụ: `A-12`, `B1-A03`)
- `UserId`: `Guid` (ID khách hàng từ JWT claim)
- `PlateNumber`: `string` (Biển số xe đỗ, chuẩn hóa viết hoa, ví dụ `51K-888.88`)
- `VehicleType`: `string` (e.g., `car4`, `suv`, `ev`)
- `StartTime`: `DateTime` (Thời điểm bắt đầu dự kiến)
- `EndTime`: `DateTime` (Thời điểm kết thúc dự kiến)
- `HoldExpiresAt`: `DateTime` (Thời điểm hết hạn giữ chỗ 15 phút, UTC)
- `Status`: `ReservationStatus` (`Pending = 0`, `Confirmed = 1`, `Cancelled = 2`, `Expired = 3`, `Completed = 4`)
- `TotalAmount`: `long` (Tổng tiền gửi xe 100% tính theo toàn bộ thời gian đặt từ `startTime` đến `endTime` dựa trên chính sách giá `LotPricingPolicy` của bãi đỗ, tối thiểu bằng block đầu `FirstBlockPrice`)
- `CreatedAt`: `DateTime` (UTC)
- `UpdatedAt`: `DateTime?` (UTC)
- `RowVersion`: `byte[]` (Optimistic concurrency token)

### 3.2. Enum `ReservationStatus`
```csharp
public enum ReservationStatus : byte
{
    Pending = 0,    // Đang tạm giữ 15 phút chờ thanh toán 100% tiền đỗ
    Confirmed = 1,  // Đã thanh toán 100% tiền đỗ thành công
    Cancelled = 2,  // Người dùng chủ động hủy giữ chỗ
    Expired = 3,    // Quá 15 phút không thanh toán -> Hết hạn & giải phóng ô
    Completed = 4   // Đã check-in vào bãi đỗ (phiên gửi xe bắt đầu)
}
```

### 3.3. EF Core Configuration & Indexing
- Bảng: `Reservations`
- Index: `[HoldExpiresAt, Status]` để background worker quét cực nhanh các reservation quá hạn (`HoldExpiresAt <= UtcNow AND Status == Pending`).
- Index: `[UserId, Status]` để tra cứu các reservation đang active của một người dùng.
- Index: `[SlotId, Status]` để kiểm tra xung đột ô đỗ.

---

## 4. Chi tiết API Endpoints

### 4.1. `POST /api/v1/reservations/pending` (Tạo Pending Reservation - Giữ chỗ 15 phút)
- **Quyền**: Authenticated (`User`, `Staff`, `Manager`, `Admin`)
- **Mục đích**: Tạm giữ ô đỗ trong 15 phút, bắt đầu đếm ngược.
- **Request Body**:
```json
{
  "parkingLotId": "b6a836fa-6979-43c7-be65-98319f394625",
  "slotId": "9e504c54-ee0d-4ea3-8cbe-ec3583ca893b",
  "plateNumber": "51K-888.88",
  "vehicleType": "car4",
  "startTime": "2026-11-04T09:00:00Z",
  "endTime": "2026-11-04T11:00:00Z"
}
```
- **Validation Rules**:
  - `parkingLotId` & `slotId`: Bắt buộc, hợp lệ Guid.
  - `plateNumber`: Bắt buộc, đúng định dạng biển số xe.
  - `startTime`: >= thời điểm hiện tại (cho phép dung sai 5 phút).
  - `endTime`: > `startTime`.
- **Xử lý nghiệp vụ**:
  1. Kiểm tra tài khoản có đang có Reservation nào ở trạng thái `Pending` chưa thanh toán không (chặn spam giữ chỗ đồng thời).
  2. Load `ParkingSlot` và `ParkingLot`. Kiểm tra bãi đỗ và ô đỗ có đang hoạt động (`IsActive == true`).
  3. Kiểm tra trạng thái hiện tại của ô: Nếu ô đỗ `Status != SlotStatus.Available` hoặc đã có `ReservedUntil > UtcNow` -> Trả về `400 BadRequest` / `409 Conflict` với mã lỗi `SLOT_NOT_AVAILABLE` (hoặc `SLOT_TAKEN`).
  4. Cập nhật ô đỗ:
     `slot.MarkAsReserved(userId, plateNumber, DateTime.UtcNow.AddMinutes(15));`
  5. Tính toán chính xác **100% tiền bãi đỗ (`totalAmount`)** theo chính sách giá của bãi đỗ (`LotPricingPolicy`) cho khoảng thời gian từ `startTime` đến `endTime` (theo công thức biểu phí SRS 3.5.1: bao gồm FirstBlockPrice, các giờ tiếp theo theo HourlyPrice và phụ thu qua đêm OvernightFee nếu có).
  6. Tạo bản ghi `Reservation` với `Status = ReservationStatus.Pending`, `TotalAmount = calculatedAmount`, `HoldExpiresAt = DateTime.UtcNow.AddMinutes(15)`.
  7. Lưu vào database trong transaction / UnitOfWork.
  8. Gửi SignalR broadcast: `SlotStatusChanged` tới group tầng và toàn hệ thống.
  9. Trả về HTTP `201 Created` với `ApiResponse<ReservationDto>` kèm `totalAmount` và `remainingHoldSeconds: 900`.

- **Response `201 Created`** (Được làm gọn - JSON Slimming, chỉ trả về đúng các trường cần thiết):
```json
{
  "success": true,
  "message": "Tạm giữ chỗ thành công. Vui lòng thanh toán 100% tiền đỗ trong vòng 15 phút.",
  "data": {
    "id": "c1f7b882-9cb4-486a-bdf3-8d05fc13b412",
    "reservationCode": "RES-20261104-582910",
    "parkingLotId": "b6a836fa-6979-43c7-be65-98319f394625",
    "slotId": "9e504c54-ee0d-4ea3-8cbe-ec3583ca893b",
    "slotCode": "A-12",
    "plateNumber": "51K-888.88",
    "startTime": "2026-11-04T09:00:00Z",
    "endTime": "2026-11-04T11:00:00Z",
    "holdExpiresAt": "2026-11-04T09:15:00Z",
    "remainingHoldSeconds": 900,
    "status": "Pending",
    "totalAmount": 50000
  },
  "errors": null
}
```

### 4.2. `GET /api/v1/reservations/{id}` (Lấy thông tin chi tiết & trạng thái đếm ngược)
- **Quyền**: Authenticated (Chính chủ hoặc Staff/Admin/Manager)
- **Response**: Trả về `ReservationDto` với `remainingHoldSeconds` tính động (`(HoldExpiresAt - UtcNow).TotalSeconds`, nếu < 0 thì 0).

### 4.3. `GET /api/v1/reservations/active` (Lấy lượt đặt chỗ / giữ chỗ hiện tại của người dùng)
- **Quyền**: Authenticated
- **Mục đích**: Frontend hiển thị thanh trạng thái đếm ngược nếu người dùng refresh trang hoặc quay lại app.

### 4.4. `POST /api/v1/reservations/{id}/cancel` (Hủy giữ chỗ trước hạn)
- **Quyền**: Authenticated (Chính chủ hoặc Staff/Admin/Manager)
- **Xử lý**: Nếu reservation đang `Pending`, chuyển `Status = Cancelled`, giải phóng slot `slot.MarkAsAvailable()`, phát SignalR broadcast.

---

## 5. Tác vụ nền tự động thu hồi (Background Worker - `ReservationExpirationWorker`)
- Đăng ký như một `IHostedService` (`BackgroundService`) trong `SmartParking.Parking.API`.
- Chu kỳ chạy: Mỗi 30 giây một lần.
- Thao tác:
  1. Lấy danh sách các `Reservation` có `Status == ReservationStatus.Pending` và `HoldExpiresAt <= DateTime.UtcNow`.
  2. Với mỗi reservation quá hạn:
     - Đổi `Status = ReservationStatus.Expired`.
     - Tìm slot tương ứng, kiểm tra nếu slot vẫn đang bị giữ bởi reservation này thì chuyển về `slot.MarkAsAvailable()`.
     - Lưu DbContext.
     - Broadcast SignalR `SlotStatusChanged` để cập nhật trạng thái ô sang màu xanh (Available).

---

## 6. Định tuyến API Gateway
Cập nhật `SmartParking.ApiGateway/appsettings.json`:
Thêm route chuyển tiếp:
```json
"reservation-v1-route": {
  "ClusterId": "parking-cluster",
  "RateLimiterPolicy": "GeneralPolicy",
  "Match": {
    "Path": "/api/v1/reservations/{**catch-all}"
  }
}
```

---

## 7. Kế hoạch Kiểm thử & Chất lượng (Testing & DoD)
1. **Unit Tests (Target > 90% coverage)**:
   - `CreatePendingReservationCommandHandlerTests`: Kiểm tra tạo thành công, giữ ô đỗ 15 phút, tính toán thời gian `holdExpiresAt`.
   - Kiểm tra các lỗi nghiệp vụ: Ô không tồn tại (`404`), Ô đã bị giữ/đỗ trước đó (`400/409 SLOT_NOT_AVAILABLE`), người dùng đã có reservation pending khác (`400 ACTIVE_RESERVATION_EXISTS`).
   - `ReservationExpirationWorkerTests`: Kiểm tra logic tự động quét và thu hồi ô đỗ quá 15 phút.
   - `ReservationsControllerTests`: Kiểm tra HTTP status codes, định dạng ApiResponse chuẩn.
2. **Migration EF Core**:
   - Chạy lệnh `dotnet ef migrations add AddReservationSupport` trên `SmartParking.Parking.Persistence`.
   - Update database schema đảm bảo tính toàn vẹn.

