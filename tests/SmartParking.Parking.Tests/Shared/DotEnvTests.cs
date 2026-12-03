using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Shared.Infrastructure.Configuration;

namespace SmartParking.Parking.Tests.Shared;

[Collection(ParkingApiCollection.Name)]
public class DotEnvTests
{
    [Fact]
    public void Load_WithNonExistentPath_ShouldNotThrow()
    {
        var act = () => DotEnv.Load("non_existent_file_path.env");
        act.Should().NotThrow();
    }

    [Fact]
    public void Load_WithValidEnvFile_ShouldSetEnvironmentVariablesAndAliases()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            var lines = new[]
            {
                "# This is a comment",
                "",
                "   ",
                "INVALID_LINE_NO_EQUALS",
                "=NO_KEY",
                "JWT_SECRET=\"SuperSecretJwtSecretKey123456789!\"",
                "JWT_ISSUER='SmartParking.Identity'",
                "JWT_AUDIENCE=SmartParking.Client",
                "JWT_EXPIRY_MINUTES=60",
                "JWT_REFRESH_TOKEN_EXPIRY_DAYS=7",
                "GOOGLE_CLIENT_ID=google_client_id_val",
                "MAIL_SMTP_SERVER=smtp.gmail.com",
                "MAIL_PORT=587",
                "MAIL_ENABLE_SSL=true",
                "MAIL_SENDER_NAME=\"Smart Parking\"",
                "MAIL_SENDER_EMAIL=support@smartparking.com",
                "MAIL_PASSWORD=\"app pass word test\"",
                "DB_CONNECTION_STRING=Server=localhost;Database=Identity;",
                "REDIS_CONNECTION_STRING=localhost:6379",
                "ADMIN_EMAIL=admin@smartparking.com",
                "ADMIN_PASSWORD=AdminPass123!",
                "ADMIN_FULL_NAME=Super Admin",
                "ADMIN_PHONE=0909090909",
                "SUPABASE_URL=https://test.supabase.co",
                "SUPABASE_SERVICE_ROLE_KEY=testservicekey",
                "SUPABASE_STORAGE_BUCKET=avatars"
            };

            File.WriteAllLines(tempFile, lines);

            DotEnv.Load(tempFile);

            Environment.GetEnvironmentVariable("JWT_SECRET").Should().Be("SuperSecretJwtSecretKey123456789!");
            Environment.GetEnvironmentVariable("JwtSettings__Secret").Should().Be("SuperSecretJwtSecretKey123456789!");
            Environment.GetEnvironmentVariable("JwtSettings__Issuer").Should().Be("SmartParking.Identity");
            Environment.GetEnvironmentVariable("JwtSettings__Audience").Should().Be("SmartParking.Client");
            Environment.GetEnvironmentVariable("JwtSettings__ExpiryMinutes").Should().Be("60");
            Environment.GetEnvironmentVariable("JwtSettings__RefreshTokenExpiryDays").Should().Be("7");
            Environment.GetEnvironmentVariable("GoogleSettings__ClientId").Should().Be("google_client_id_val");
            Environment.GetEnvironmentVariable("MailSettings__SmtpServer").Should().Be("smtp.gmail.com");
            Environment.GetEnvironmentVariable("MailSettings__Port").Should().Be("587");
            Environment.GetEnvironmentVariable("MailSettings__EnableSsl").Should().Be("true");
            Environment.GetEnvironmentVariable("MailSettings__SenderName").Should().Be("Smart Parking");
            Environment.GetEnvironmentVariable("MailSettings__SenderEmail").Should().Be("support@smartparking.com");
            Environment.GetEnvironmentVariable("MailSettings__Password").Should().Be("apppasswordtest");
            Environment.GetEnvironmentVariable("ConnectionStrings__IdentityDb").Should().Be("Server=localhost;Database=Identity;");
            Environment.GetEnvironmentVariable("ConnectionStrings__Redis").Should().Be("localhost:6379");
            Environment.GetEnvironmentVariable("DefaultAdmin__Email").Should().Be("admin@smartparking.com");
            Environment.GetEnvironmentVariable("DefaultAdmin__Password").Should().Be("AdminPass123!");
            Environment.GetEnvironmentVariable("DefaultAdmin__FullName").Should().Be("Super Admin");
            Environment.GetEnvironmentVariable("DefaultAdmin__PhoneNumber").Should().Be("0909090909");
            Environment.GetEnvironmentVariable("SupabaseSettings__Url").Should().Be("https://test.supabase.co");
            Environment.GetEnvironmentVariable("SupabaseSettings__ServiceRoleKey").Should().Be("testservicekey");
            Environment.GetEnvironmentVariable("SupabaseSettings__StorageBucket").Should().Be("avatars");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
