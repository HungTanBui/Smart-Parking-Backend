using FluentValidation;

namespace SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

public class CalculateEtaQueryValidator : AbstractValidator<CalculateEtaQuery>
{
    private static readonly string[] AllowedModes = ["driving", "motorcycle", "walking", "bicycling", "transit"];

    public CalculateEtaQueryValidator()
    {
        RuleFor(x => x.OriginLatitude)
            .InclusiveBetween(-90.0, 90.0)
            .WithMessage("Vĩ độ điểm xuất phát (OriginLatitude) phải nằm trong khoảng từ -90 đến 90 độ.");

        RuleFor(x => x.OriginLongitude)
            .InclusiveBetween(-180.0, 180.0)
            .WithMessage("Kinh độ điểm xuất phát (OriginLongitude) phải nằm trong khoảng từ -180 đến 180 độ.");

        RuleFor(x => x.DestinationLatitude)
            .InclusiveBetween(-90.0, 90.0)
            .WithMessage("Vĩ độ điểm đích (DestinationLatitude) phải nằm trong khoảng từ -90 đến 90 độ.");

        RuleFor(x => x.DestinationLongitude)
            .InclusiveBetween(-180.0, 180.0)
            .WithMessage("Kinh độ điểm đích (DestinationLongitude) phải nằm trong khoảng từ -180 đến 180 độ.");

        RuleFor(x => x.Mode)
            .Must(mode => string.IsNullOrWhiteSpace(mode) || AllowedModes.Contains(mode.Trim().ToLowerInvariant()))
            .WithMessage("Phương thức di chuyển không hợp lệ. Hỗ trợ: driving, motorcycle, walking, bicycling, transit.");
    }
}
