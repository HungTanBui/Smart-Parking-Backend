namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>User-facing messages of the floor / zone / slot API (Vietnamese).</summary>
public static class ParkingStructureMessages
{
    public const string FloorNotFound = "Không tìm thấy tầng.";
    public const string ZoneNotFound = "Không tìm thấy khu.";
    public const string SlotNotFound = "Không tìm thấy ô đỗ.";

    public const string FloorNumberExists = "Bãi đỗ đã có tầng số này.";
    public const string ZoneCodeExists = "Mã khu đã tồn tại trong bãi đỗ.";
    public const string FloorHasActiveSlots = "Không thể xóa tầng còn ô đỗ đang hoạt động. Hãy xóa các ô trong tầng trước.";
    public const string ZoneHasActiveSlots = "Không thể xóa khu còn ô đỗ đang hoạt động. Hãy xóa các ô trong khu trước.";
    public const string SlotInUse = "Không thể xóa ô đang có xe đỗ hoặc đã được đặt trước.";
    public const string SlotReservedForAnotherPlate = "Ô này đang được giữ cho một lượt đặt chỗ của xe khác. Vui lòng chọn ô đỗ khác.";
    public const string SlotHasActiveReservation = "Ô này đang được giữ cho một lượt đặt chỗ đã thanh toán, chưa thể chuyển về trống. Hãy hủy lượt đặt chỗ trước.";
    public const string SlotCodesTaken = "Mã ô đã tồn tại: {0}. Hãy chọn số bắt đầu khác hoặc bỏ trống để hệ thống tự chọn.";
    public const string SlotCodeConflict = "Mã ô vừa được tạo bởi thao tác khác. Vui lòng thử lại.";
    public const string SlotNumberOverflow = "Số thứ tự ô vượt quá 999. Hãy giảm số lượng hoặc số bắt đầu.";
    public const string SlotCodeAmbiguous = "Mã ô {0} có ở nhiều bãi đỗ. Vui lòng truyền lotId.";
    public const string FloorStatusUnchanged = "Tầng đã ở trạng thái này.";
    public const string FloorUnderMaintenance = "{0} đang bảo trì, không nhận xe hoặc đặt chỗ mới. Vui lòng chọn ô ở tầng khác.";

    public const string FloorCreated = "Tạo tầng thành công.";
    public const string FloorUpdated = "Cập nhật tầng thành công.";
    public const string FloorDeleted = "Đã xóa tầng.";
    public const string FloorUnderMaintenanceSet = "Đã chuyển tầng sang bảo trì.";
    public const string FloorUnderMaintenanceWithCars = "Đã chuyển tầng sang bảo trì. Tầng còn {0} xe đang đỗ và {1} ô đã đặt trước: các xe này vẫn ra vào bình thường.";
    public const string FloorReopened = "Đã mở lại tầng.";
    public const string ZoneCreated = "Tạo khu thành công.";
    public const string ZoneUpdated = "Cập nhật khu thành công.";
    public const string ZoneDeleted = "Đã xóa khu.";
    public const string SlotsCreated = "Đã tạo {0} ô đỗ.";
    public const string SlotUpdated = "Cập nhật ô đỗ thành công.";
    public const string SlotDeleted = "Đã xóa ô đỗ.";
    public const string SlotsBatchUpdated = "Đã cập nhật hàng loạt {0} ô đỗ.";
    public const string FloorLayoutSaved = "Đã lưu sơ đồ bố trí tầng.";

    // Field validation
    public const string FloorNumberInvalid = "Số tầng phải từ -10 đến 200 (0 là tầng trệt, số âm là tầng hầm).";
    public const string FloorNameRequired = "Vui lòng nhập tên tầng.";
    public const string FloorNameTooLong = "Tên tầng tối đa 100 ký tự.";
    public const string ShortNameTooLong = "Tên ngắn của tầng tối đa 20 ký tự.";
    public const string SlotPrefixInvalid = "Tiền tố mã ô chỉ gồm chữ in hoa không dấu và số, 1–5 ký tự (ví dụ: G, 1, B1).";
    public const string ElevationInvalid = "Cao độ tầng phải từ -100 đến 1000 mét.";
    public const string ZoneCodeInvalid = "Mã khu chỉ gồm chữ in hoa không dấu và số, 1–5 ký tự (ví dụ: A, B2).";
    public const string ZoneNameRequired = "Vui lòng nhập tên khu.";
    public const string ZoneNameTooLong = "Tên khu tối đa 100 ký tự.";
    public const string ZoneDescriptionTooLong = "Mô tả khu tối đa 255 ký tự.";
    public const string SlotCountInvalid = "Số ô tạo mỗi lần phải từ 1 đến 200.";
    public const string StartNumberInvalid = "Số bắt đầu phải từ 1 đến 999.";
    public const string SlotTypeRequired = "Vui lòng chọn loại ô.";
    public const string SlotTypeInvalid = "Loại ô phải là Standard, VIP, Handicap, EV hoặc SubscriptionOnly.";
    public const string SlotStatusInvalid = "Trạng thái ô phải là Available, Reserved, Occupied, Maintenance hoặc Unavailable.";
    public const string SlotIdsRequired = "Vui lòng chọn ít nhất một ô đỗ.";
    public const string BatchChangeRequired = "Vui lòng chọn loại ô hoặc trạng thái cần cập nhật.";
    public const string OrientationInvalid = "Hướng ô đỗ phải là vertical hoặc horizontal.";
    public const string CoordinateInvalid = "Tọa độ 3D phải là số hữu hạn trong khoảng -10.000 đến 10.000.";
    public const string FloorStatusRequired = "Vui lòng chọn trạng thái tầng.";
    public const string FloorStatusInvalid = "Trạng thái tầng phải là Open hoặc Maintenance.";
    public const string FloorStatusReasonTooLong = "Lý do tối đa 500 ký tự.";

    // IoT Sensor & MQTT Simulation
    public const string SensorSimulatedSuccess = "Giả lập tín hiệu cảm biến ô đỗ thành công.";
    public const string SensorBatchSimulatedSuccess = "Giả lập hàng loạt tín hiệu cảm biến thành công.";
    public const string SensorAutoSimConfiguredSuccess = "Cập nhật chế độ tự động giả lập cảm biến thành công.";
    public const string SensorStatusRetrievedSuccess = "Lấy trạng thái kết nối cảm biến MQTT thành công.";
    public const string SensorTelemetryIngestedSuccess = "Tiếp nhận tín hiệu cảm biến ô đỗ thành công.";
    public const string SensorTelemetryEventsRetrievedSuccess = "Lấy nhật ký tín hiệu cảm biến ô đỗ thành công.";
    public const string SensorTelemetrySignalRequired = "Vui lòng cung cấp trạng thái cảm biến hợp lệ (occupied, status hoặc distanceCm).";
    public const string SensorTelemetrySignalInvalid = "Tín hiệu cảm biến không hợp lệ. Chỉ chấp nhận \"Có xe\", \"Trống\", boolean hoặc khoảng cách distanceCm >= 0.";
    public const string AutoSimulationRequiresLotForManager = "Quản lý bãi xe phải chỉ định bãi đỗ cụ thể để bật hoặc tắt chế độ tự động giả lập.";
}
