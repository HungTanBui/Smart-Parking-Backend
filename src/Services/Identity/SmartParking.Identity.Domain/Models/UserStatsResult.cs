namespace SmartParking.Identity.Domain.Models;

public record UserStatsResult(
    int TotalUsers,
    int ActiveUsers,
    int InactiveUsers,
    int AdminCount,
    int ManagerCount,
    int StaffCount,
    int CustomerCount
);

