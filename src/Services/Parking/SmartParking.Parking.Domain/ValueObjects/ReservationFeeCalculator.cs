namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// Domain service tính toán 100% tiền phí gửi xe cho một lượt đặt chỗ trước (Reservation)
/// theo biểu phí SRS 3.5.1 và chính sách giá của bãi đỗ.
/// </summary>
public static class ReservationFeeCalculator
{
    /// <summary>
    /// Tính toán 100% chi phí gửi xe dựa trên thời gian bắt đầu, kết thúc dự kiến và chính sách giá.
    /// </summary>
    /// <param name="startTimeUtc">Thời gian bắt đầu đặt chỗ (UTC).</param>
    /// <param name="endTimeUtc">Thời gian kết thúc đặt chỗ (UTC).</param>
    /// <param name="pricing">Chính sách giá áp dụng của bãi đỗ xe.</param>
    /// <returns>Bộ giá trị gồm tổng số phút, số tiền VND (100% chi phí) và chuỗi thời lượng hiển thị.</returns>
    public static (int TotalMinutes, long TotalAmount, string FormattedDuration) Calculate(
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        PricingTerms pricing)
    {
        if (endTimeUtc <= startTimeUtc)
        {
            return (0, 0, "00h 00m");
        }

        var rawMinutes = (int)Math.Max(1, Math.Ceiling((endTimeUtc - startTimeUtc).TotalMinutes));
        var hours = rawMinutes / 60;
        var mins = rawMinutes % 60;
        var formattedDuration = $"{hours:D2}h {mins:D2}m";

        var rounding = pricing.RoundingMinutes > 0 ? pricing.RoundingMinutes : 15;
        var roundedMinutes = (int)(Math.Ceiling(rawMinutes / (double)rounding) * rounding);

        var firstBlockMins = pricing.FirstBlockMinutes > 0 ? pricing.FirstBlockMinutes : 90;
        var firstBlockPrice = pricing.FirstBlockPrice > 0 ? pricing.FirstBlockPrice : 30_000;
        var hourlyPrice = pricing.HourlyPrice > 0 ? pricing.HourlyPrice : 10_000;
        var extendedBlockMins = pricing.ExtendedBlockMinutes > 0 ? pricing.ExtendedBlockMinutes : 720;
        var extendedBlockPrice = pricing.ExtendedBlockPrice > 0 ? pricing.ExtendedBlockPrice : 75_000;
        var overnightFee = pricing.OvernightFee >= 0 ? pricing.OvernightFee : 50_000;

        long baseDurationFee;
        if (roundedMinutes <= firstBlockMins)
        {
            baseDurationFee = firstBlockPrice;
        }
        else if (roundedMinutes <= 1440)
        {
            var extraHours = (long)Math.Ceiling((roundedMinutes - firstBlockMins) / 60.0);
            baseDurationFee = firstBlockPrice + extraHours * hourlyPrice;
        }
        else
        {
            // Vượt quá 24h: Giá 24h cơ sở + phụ thu theo block gia hạn
            var fee24h = firstBlockPrice + (long)Math.Ceiling((1440 - firstBlockMins) / 60.0) * hourlyPrice;
            var extraBlocks = (long)Math.Ceiling((roundedMinutes - 1440) / (double)extendedBlockMins);
            baseDurationFee = fee24h + extraBlocks * extendedBlockPrice;
        }

        var overnightCount = CountOvernightPeriods(startTimeUtc, endTimeUtc, pricing.OvernightStart, pricing.OvernightEnd);
        var totalAmount = baseDurationFee + (overnightCount * overnightFee);

        return (rawMinutes, totalAmount, formattedDuration);
    }

    /// <summary>
    /// Đếm số lần thời gian đỗ xe giao cắt với khung giờ qua đêm (theo múi giờ Việt Nam UTC+7).
    /// </summary>
    /// <param name="startTimeUtc">Thời gian bắt đầu (UTC).</param>
    /// <param name="endTimeUtc">Thời gian kết thúc (UTC).</param>
    /// <param name="overnightStart">Thời điểm bắt đầu tính phí qua đêm.</param>
    /// <param name="overnightEnd">Thời điểm kết thúc tính phí qua đêm.</param>
    /// <returns>Số khung giờ qua đêm giao cắt.</returns>
    public static int CountOvernightPeriods(
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        TimeOnly overnightStart,
        TimeOnly overnightEnd)
    {
        if (endTimeUtc <= startTimeUtc)
        {
            return 0;
        }

        var startVn = startTimeUtc.AddHours(7);
        var endVn = endTimeUtc.AddHours(7);

        var count = 0;
        var minDate = DateOnly.FromDateTime(startVn).AddDays(-1);
        var maxDate = DateOnly.FromDateTime(endVn);

        for (var date = minDate; date <= maxDate; date = date.AddDays(1))
        {
            DateTime windowStart;
            DateTime windowEnd;

            if (overnightStart > overnightEnd)
            {
                windowStart = date.ToDateTime(overnightStart);
                windowEnd = date.AddDays(1).ToDateTime(overnightEnd);
            }
            else
            {
                windowStart = date.ToDateTime(overnightStart);
                windowEnd = date.ToDateTime(overnightEnd);
            }

            var overlapStart = startVn > windowStart ? startVn : windowStart;
            var overlapEnd = endVn < windowEnd ? endVn : windowEnd;

            if (overlapEnd > overlapStart)
            {
                count++;
            }
        }

        return count;
    }
}

