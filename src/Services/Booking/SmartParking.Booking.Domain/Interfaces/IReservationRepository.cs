using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Interfaces;

/// <summary>
/// Aggregated counts of a user's non-failed reservations across the 5 UI lifecycle states.
/// </summary>
/// <param name="Total">Total matching reservations.</param>
/// <param name="PendingPayment">Active unpaid payment holds.</param>
/// <param name="Confirmed">Paid bookings scheduled in the future.</param>
/// <param name="Active">Paid bookings currently inside their scheduled window.</param>
/// <param name="Expired">Paid bookings whose window has ended or completed stays.</param>
/// <param name="Cancelled">User/lot cancellations and expired unpaid holds.</param>
public sealed record ReservationHistorySummary(
    int Total,
    int PendingPayment,
    int Confirmed,
    int Active,
    int Expired,
    int Cancelled);

/// <summary>
/// Minimal reservation metadata returned for a lot's payment revenue attribution and dashboard display.
/// </summary>
/// <param name="Id">Reservation identifier.</param>
/// <param name="PlateNumber">Registered vehicle license plate.</param>
/// <param name="VehicleType">Vehicle category or engine type code.</param>
/// <param name="BookingType">Reservation pricing type (Hourly or Monthly).</param>
public sealed record LotReservationReferenceMetadata(
    Guid Id,
    string PlateNumber,
    string VehicleType,
    BookingType BookingType);

/// <summary>
/// Interface truy xuất và quản lý lưu trữ thực thể đặt chỗ trước (Reservation).
/// </summary>
public interface IReservationRepository
{
    /// <summary>
    /// Lấy thông tin đặt chỗ theo ID.
    /// </summary>
    /// <param name="id">Mã GUID của lượt đặt chỗ.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>Thực thể <see cref="Reservation"/> hoặc null nếu không tìm thấy.</returns>
    Task<Reservation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy thông tin đặt chỗ theo mã hiển thị thân thiện (ReservationCode).
    /// </summary>
    /// <param name="reservationCode">Mã đặt chỗ (ví dụ: RES-20261104-123456).</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>Thực thể <see cref="Reservation"/> hoặc null nếu không tìm thấy.</returns>
    Task<Reservation?> GetByCodeAsync(string reservationCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy lượt đặt chỗ đang có hiệu lực gần nhất của người dùng (Pending hoặc Confirmed).
    /// </summary>
    /// <param name="userId">ID người dùng.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>Thực thể <see cref="Reservation"/> active gần nhất hoặc null.</returns>
    Task<Reservation?> GetActiveByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy lượt đặt chỗ Confirmed đang có hiệu lực cho xe khi check-in vào bãi.
    /// </summary>
    /// <param name="plateNumber">Biển số xe.</param>
    /// <param name="lotId">ID bãi đỗ xe.</param>
    /// <param name="nowUtc">Thời điểm hiện tại (UTC).</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    /// <returns>Thực thể <see cref="Reservation"/> hoặc null.</returns>
    /// <summary>
    /// Pending or Confirmed reservations of a plate at a lot that have not ended yet, soonest first (staff lookup).
    /// </summary>
    Task<IReadOnlyList<Reservation>> GetLiveForPlateAtLotAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default);

    Task<Reservation?> GetActiveConfirmedForPlateAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Finds the earliest confirmed reservation overlapping a stay.</summary>
    /// <param name="plateNumber">Vehicle plate.</param>
    /// <param name="lotId">Parking lot.</param>
    /// <param name="fromUtc">Stay start in UTC.</param>
    /// <param name="toUtc">Stay end in UTC.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reservation, or null.</returns>
    Task<Reservation?> GetConfirmedOverlappingForPlateAsync(string plateNumber, Guid lotId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);

    /// <summary>
    /// Every booking of a plate, at any lot, that overlaps a time range and was not cancelled or failed, soonest first.
    /// Lets the gate explain why a plate cannot enter with a booking (another lot, too early, used, ended, not paid).
    /// </summary>
    /// <param name="plateNumber">Plate, with or without separators.</param>
    /// <param name="fromUtc">Start of the range (UTC).</param>
    /// <param name="toUtc">End of the range (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The bookings.</returns>
    Task<IReadOnlyList<Reservation>> GetNearForPlateAsync(string plateNumber, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kiểm tra biển số xe có đang gắn với lượt đặt chỗ đang có hiệu lực (Pending còn hạn hoặc Confirmed chưa hết giờ) hay không.
    /// </summary>
    Task<bool> HasActiveReservationForPlateAsync(string plateNumber, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kiểm tra người dùng có đang giữ lượt đặt chỗ nào ở trạng thái Pending chưa hoàn tất thanh toán không.
    /// </summary>
    /// <param name="userId">ID người dùng.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>True nếu đang có Pending reservation còn hạn.</returns>
    Task<bool> HasActivePendingReservationAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the slot already has an unexpired Pending or a Confirmed reservation overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="slotId">ID ô đỗ.</param>
    /// <param name="startUtc">Thời gian bắt đầu (UTC).</param>
    /// <param name="endUtc">Thời gian kết thúc (UTC).</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    /// <returns>True nếu có đặt chỗ trùng lịch.</returns>
    Task<bool> HasOverlappingReservationAsync(Guid slotId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the slot already has an unexpired Pending or a Confirmed reservation overlapping [startUtc, endUtc),
    /// optionally excluding a specific reservation (used when extending an existing reservation).
    /// </summary>
    /// <param name="slotId">Parking slot ID.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="excludeReservationId">Optional reservation ID to exclude from the overlap check.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if another overlapping reservation exists.</returns>
    Task<bool> HasOverlappingReservationAsync(Guid slotId, DateTime startUtc, DateTime endUtc, Guid? excludeReservationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ids of the lot's slots that have an unexpired Pending or a Confirmed reservation overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="lotId">ID bãi đỗ.</param>
    /// <param name="startUtc">Thời gian bắt đầu (UTC).</param>
    /// <param name="endUtc">Thời gian kết thúc (UTC).</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    /// <returns>Tập hợp các SlotId đang bận.</returns>
    /// <summary>
    /// The plate's live (unexpired Pending or Confirmed) reservation overlapping the window,
    /// in any lot: one car cannot use two booked places at the same time.
    /// </summary>
    Task<Reservation?> FindOverlappingReservationForPlateAsync(string plateNumber, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlySet<Guid>> GetBusySlotIdsAsync(Guid lotId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active booked intervals (<see cref="ReservationStatus.Confirmed"/> or unexpired <see cref="ReservationStatus.Pending"/>)
    /// in a parking lot overlapping [fromUtc, toUtc), ordered chronologically by start time.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="fromUtc">Query window start time (UTC).</param>
    /// <param name="toUtc">Query window end time (UTC).</param>
    /// <param name="slotCode">Optional slot code filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Read-only list of slot code and booked UTC time interval tuples.</returns>
    Task<IReadOnlyList<(string SlotCode, DateTime StartTime, DateTime EndTime)>> GetActiveIntervalsByLotAsync(
        Guid lotId,
        DateTime fromUtc,
        DateTime toUtc,
        string? slotCode = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of a user's reservations, newest first.
    /// </summary>
    /// <param name="userId">ID người dùng.</param>
    /// <param name="status">Trạng thái lọc.</param>
    /// <param name="search">Từ khóa tìm kiếm.</param>
    /// <param name="page">Số trang (1-based).</param>
    /// <param name="pageSize">Kích thước trang.</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    /// <returns>Danh sách kết quả và tổng số bản ghi.</returns>
    Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetPagedByUserAsync(
        Guid userId, ReservationStatus? status, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Finds reservations for a single lot in descending creation order.</summary>
    /// <param name="lotId">The parking lot to search.</param>
    /// <param name="search">Optional reservation code, plate, or slot fragment.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="pageSize">The maximum number of rows to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching page and the total number of matches.</returns>
    Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetPagedByLotAsync(
        Guid lotId, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of a user's reservations filtered by the 5 effective UI lifecycle states, newest first.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="lifecycleStatus">Optional lifecycle filter (<c>pending_payment</c>, <c>confirmed</c>, <c>active</c>, <c>expired</c>, <c>cancelled</c>, or null).</param>
    /// <param name="search">Optional keyword search across reservation code, plate, slot code, or lot name.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Items per page.</param>
    /// <param name="nowUtc">Reference UTC timestamp for time-derived lifecycle states.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged reservation entities and total matching count.</returns>
    Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetHistoryPagedByUserAsync(
        Guid userId,
        string? lifecycleStatus,
        string? search,
        int page,
        int pageSize,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aggregates counts across all 5 effective UI lifecycle states for a user's reservation history.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="search">Optional keyword search matching history listing.</param>
    /// <param name="nowUtc">Reference UTC timestamp for time-derived lifecycle states.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Lifecycle summary counts.</returns>
    Task<ReservationHistorySummary> GetHistorySummaryByUserAsync(
        Guid userId,
        string? search,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy danh sách các lượt đặt chỗ Pending đã quá hạn 15 phút để Background Worker xử lý thu hồi.
    /// </summary>
    /// <param name="nowUtc">Thời điểm hiện tại (UTC).</param>
    /// <param name="limit">Số lượng bản ghi tối đa lấy mỗi lần quét.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>Danh sách các đặt chỗ quá hạn.</returns>
    /// <summary>
    /// Confirmed reservations that start by <paramref name="toUtc"/> and have not ended at <paramref name="fromUtc"/>
    /// (for placing the Parking hold; includes ones whose start passed while the worker was down).
    /// </summary>
    Task<IReadOnlyList<Reservation>> GetConfirmedStartingBetweenAsync(DateTime fromUtc, DateTime toUtc, int limit = 100, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Reservation>> GetExpiredPendingReservationsAsync(DateTime nowUtc, int limit = 50, CancellationToken cancellationToken = default);

    /// <summary>
    /// Thêm mới một lượt đặt chỗ vào cơ sở dữ liệu.
    /// </summary>
    /// <param name="reservation">Thực thể đặt chỗ cần thêm.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Đánh dấu cập nhật thực thể đặt chỗ.
    /// </summary>
    /// <param name="reservation">Thực thể đặt chỗ cần cập nhật.</param>
    void Update(Reservation reservation);

    /// <summary>Whether the user has a Pending booking whose hold already lapsed but the expiry worker has not processed yet.</summary>
    Task<bool> HasLapsedPendingReservationAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Any other live booking that overlaps <paramref name="self"/> on the same slot or plate. Checked after insert:
    /// two concurrent requests then never both win (worst case both fail and the driver retries).
    /// </summary>
    Task<Reservation?> FindOtherLiveOverlapAsync(Reservation self, CancellationToken cancellationToken = default);

    /// <summary>The user's Pending booking whose hold is still running, if any.</summary>
    Task<Reservation?> GetLivePendingByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The user's Pending bookings whose hold already lapsed.</summary>
    Task<IReadOnlyList<Reservation>> GetLapsedPendingByUserIdAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Gets live Confirmed or unexpired Pending reservations for slots in a parking lot at the specified UTC time.</summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="asOfUtc">Evaluation UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of live slot-bound reservations.</returns>
    Task<IReadOnlyList<Reservation>> GetLiveSlotBookingsByLotAsync(Guid parkingLotId, DateTime asOfUtc, CancellationToken cancellationToken = default);

    /// <summary>Gets reservation IDs with vehicle plate, vehicle type, and booking type metadata for a lot.</summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="LotReservationReferenceMetadata"/> items for the lot.</returns>
    Task<IReadOnlyList<LotReservationReferenceMetadata>> GetReservationReferenceMetadataByLotAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);
}
