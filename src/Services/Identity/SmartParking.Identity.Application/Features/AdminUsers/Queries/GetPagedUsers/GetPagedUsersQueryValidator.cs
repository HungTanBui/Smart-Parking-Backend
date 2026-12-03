using FluentValidation;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;

/// <summary>
/// Validator for GetPagedUsersQuery enforcing safe bounds on pagination and filters.
/// </summary>
public class GetPagedUsersQueryValidator : AbstractValidator<GetPagedUsersQuery>
{
    public const int MaxPageSize = 50;

    private static readonly string[] AllowedRoles = ["all", "admin", "manager", "staff", "user"];
    private static readonly string[] AllowedStatuses = ["all", "active", "inactive"];

    public GetPagedUsersQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Số trang phải lớn hơn hoặc bằng 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithMessage($"Số lượng phần tử trên mỗi trang phải từ 1 đến {MaxPageSize}.");

        RuleFor(x => x.Search)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Search))
            .WithMessage("Từ khóa tìm kiếm không được vượt quá 100 ký tự.");

        RuleFor(x => x.Role)
            .Must(role => AllowedRoles.Contains(role!.Trim().ToLowerInvariant()))
            .When(x => !string.IsNullOrWhiteSpace(x.Role))
            .WithMessage("Vai trò lọc không hợp lệ. Các giá trị hợp lệ: all, admin, manager, staff, user.");

        RuleFor(x => x.Status)
            .Must(status => AllowedStatuses.Contains(status!.Trim().ToLowerInvariant()))
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage("Trạng thái lọc không hợp lệ. Các giá trị hợp lệ: all, active, inactive.");
    }
}

