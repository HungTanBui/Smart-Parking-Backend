namespace SmartParking.Shared.Infrastructure.Configuration;

/// <summary>
/// Lightweight .env file loader for .NET microservices.
/// Traverses up directories to find .env, parses key=value pairs,
/// sets them into Environment variables, and maps aliases to ASP.NET Core config format.
/// </summary>
public static class DotEnv
{
    public static void Load(string? customPath = null)
    {
        var filePath = customPath;

        if (string.IsNullOrEmpty(filePath))
        {
            var searchRoots = new[]
            {
                Directory.GetCurrentDirectory(),
                AppDomain.CurrentDomain.BaseDirectory
            };

            foreach (var startDir in searchRoots)
            {
                var dir = new DirectoryInfo(startDir);
                for (int i = 0; i < 10 && dir != null; i++)
                {
                    var candidate = Path.Combine(dir.FullName, ".env");
                    if (File.Exists(candidate))
                    {
                        filePath = candidate;
                        break;
                    }
                    dir = dir.Parent;
                }

                if (!string.IsNullOrEmpty(filePath))
                    break;
            }
        }

        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            return;
        }

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();

            // Ignore empty lines and comments
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#"))
                continue;

            var equalsIndex = line.IndexOf('=');
            if (equalsIndex <= 0)
                continue;

            var key = line[..equalsIndex].Trim();
            var val = line[(equalsIndex + 1)..].Trim();

            // Strip surrounding quotes
            if ((val.StartsWith("\"") && val.EndsWith("\"")) ||
                (val.StartsWith("'") && val.EndsWith("'")))
            {
                if (val.Length >= 2)
                    val = val[1..^1];
            }

            // Always set raw key/value
            Environment.SetEnvironmentVariable(key, val);

            // Map friendly aliases to ASP.NET Core hierarchical naming (Key__SubKey)
            switch (key.ToUpperInvariant())
            {
                case "JWT_SECRET":
                    Environment.SetEnvironmentVariable("JwtSettings__Secret", val);
                    break;
                case "JWT_ISSUER":
                    Environment.SetEnvironmentVariable("JwtSettings__Issuer", val);
                    break;
                case "JWT_AUDIENCE":
                    Environment.SetEnvironmentVariable("JwtSettings__Audience", val);
                    break;
                case "JWT_EXPIRY_MINUTES":
                    Environment.SetEnvironmentVariable("JwtSettings__ExpiryMinutes", val);
                    break;
                case "JWT_REFRESH_TOKEN_EXPIRY_DAYS":
                    Environment.SetEnvironmentVariable("JwtSettings__RefreshTokenExpiryDays", val);
                    break;

                case "GOOGLE_CLIENT_ID":
                    Environment.SetEnvironmentVariable("GoogleSettings__ClientId", val);
                    break;

                case "MAIL_SMTP_SERVER":
                    Environment.SetEnvironmentVariable("MailSettings__SmtpServer", val);
                    break;
                case "MAIL_PORT":
                    Environment.SetEnvironmentVariable("MailSettings__Port", val);
                    break;
                case "MAIL_ENABLE_SSL":
                    Environment.SetEnvironmentVariable("MailSettings__EnableSsl", val);
                    break;
                case "MAIL_SENDER_NAME":
                    Environment.SetEnvironmentVariable("MailSettings__SenderName", val);
                    break;
                case "MAIL_SENDER_EMAIL":
                    Environment.SetEnvironmentVariable("MailSettings__SenderEmail", val);
                    break;
                case "MAIL_PASSWORD":
                    Environment.SetEnvironmentVariable("MailSettings__Password", val.Replace(" ", "").Trim());
                    break;

                case "DB_CONNECTION_STRING":
                    Environment.SetEnvironmentVariable("ConnectionStrings__IdentityDb", val);
                    break;
                case "REDIS_CONNECTION_STRING":
                    Environment.SetEnvironmentVariable("ConnectionStrings__Redis", val);
                    break;
                case "SESSION_ALLOW_WHEN_REDIS_UNAVAILABLE":
                    Environment.SetEnvironmentVariable("SessionValidation__AllowWhenRedisUnavailable", val);
                    break;

                case "ADMIN_EMAIL":
                    Environment.SetEnvironmentVariable("DefaultAdmin__Email", val);
                    break;
                case "ADMIN_PASSWORD":
                    Environment.SetEnvironmentVariable("DefaultAdmin__Password", val);
                    break;
                case "ADMIN_FULL_NAME":
                    Environment.SetEnvironmentVariable("DefaultAdmin__FullName", val);
                    break;
                case "ADMIN_PHONE":
                    Environment.SetEnvironmentVariable("DefaultAdmin__PhoneNumber", val);
                    break;
                case "STAFF_PASSWORD":
                    Environment.SetEnvironmentVariable("DefaultStaff__Password", val);
                    Environment.SetEnvironmentVariable("DefaultStaff2__Password", val);
                    break;

                case "SUPABASE_URL":
                    Environment.SetEnvironmentVariable("SupabaseSettings__Url", val);
                    break;
                case "SUPABASE_SERVICE_ROLE_KEY":
                    Environment.SetEnvironmentVariable("SupabaseSettings__ServiceRoleKey", val);
                    break;
                case "SUPABASE_STORAGE_BUCKET":
                    Environment.SetEnvironmentVariable("SupabaseSettings__StorageBucket", val);
                    break;
                case "SUPABASE_VEHICLE_BUCKET":
                    Environment.SetEnvironmentVariable("SupabaseSettings__VehicleBucket", val);
                    break;

                case "VEHICLE_DB_CONNECTION_STRING":
                    Environment.SetEnvironmentVariable("ConnectionStrings__VehicleDb", val);
                    break;
                case "PARKING_DB_CONNECTION_STRING":
                    // Empty value keeps the appsettings.json connection string
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("ConnectionStrings__ParkingDb", val);
                    break;
                case "NOTIFICATION_DB_CONNECTION_STRING":
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("ConnectionStrings__NotificationDb", val);
                    break;
                case "IDENTITY_GRPC_URL":
                    // Where other services reach Identity gRPC (staff names for the lot owner's staff page)
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("GrpcServices__IdentityUrl", val);
                    break;
                case "VEHICLE_MAX_PER_USER":
                    Environment.SetEnvironmentVariable("VehicleSettings__MaxVehiclesPerUser", val);
                    break;
                case "VEHICLE_SEED_OWNER_USER_ID":
                    Environment.SetEnvironmentVariable("VehicleSettings__SeedOwnerUserId", val);
                    break;
                case "GOOGLE_MAPS_API_KEY":
                    Environment.SetEnvironmentVariable("GoogleMaps__ApiKey", val);
                    break;
                case "GOOGLE_MAPS_CACHE_MINUTES":
                    Environment.SetEnvironmentVariable("GoogleMaps__CacheMinutes", val);
                    break;
                case "GOOGLE_MAPS_ENABLE_FALLBACK":
                    Environment.SetEnvironmentVariable("GoogleMaps__EnableFallback", val);
                    break;
                case "GOONG_API_KEY":
                    Environment.SetEnvironmentVariable("GoongMaps__ApiKey", val);
                    break;
                case "GOONG_CACHE_MINUTES":
                    Environment.SetEnvironmentVariable("GoongMaps__CacheMinutes", val);
                    break;
                case "GOONG_ENABLE_FALLBACK":
                    Environment.SetEnvironmentVariable("GoongMaps__EnableFallback", val);
                    break;
                case "VISION_BASE_URL":
                    // AI vision-service: plate recognition (Session) and face attendance (Parking)
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("VisionService__BaseUrl", val);
                    break;
                case "VISION_API_KEY":
                    Environment.SetEnvironmentVariable("VisionService__ApiKey", val);
                    break;
                case "FACE_TEMPLATE_KEY":
                    // AES-256 key (base64, 32 bytes) that encrypts face templates in the Parking database
                    Environment.SetEnvironmentVariable("FaceTemplate__EncryptionKey", val);
                    break;
                case "DEMO_DATA_ENABLED":
                    // true = seed the demo manager, demo staff and a full shift schedule (default: Development only)
                    Environment.SetEnvironmentVariable("DemoData__Enabled", val);
                    break;
                case "DEMO_DATA_PASSWORD":
                    Environment.SetEnvironmentVariable("DemoData__Password", val);
                    break;
                case "ATTENDANCE_GEOFENCE_ENABLED":
                    // true = clock-in/out outside 300 m of the lot goes to manager review (off by default)
                    Environment.SetEnvironmentVariable("Attendance__GeofenceEnabled", val);
                    break;

                case "VNPAY_TMN_CODE":
                    Environment.SetEnvironmentVariable("Vnpay__TmnCode", val);
                    break;
                case "PAYMENT_ALLOWED_RETURN_ORIGINS":
                    Environment.SetEnvironmentVariable("Payment__AllowedReturnOrigins", val);
                    break;
                case "VNPAY_HASH_SECRET":
                    Environment.SetEnvironmentVariable("Vnpay__HashSecret", val);
                    break;
                case "VNPAY_BASE_URL":
                    Environment.SetEnvironmentVariable("Vnpay__BaseUrl", val);
                    break;
                case "VNPAY_RETURN_URL":
                    Environment.SetEnvironmentVariable("Vnpay__ReturnUrl", val);
                    break;
                case "VNPAY_VERSION":
                    Environment.SetEnvironmentVariable("Vnpay__Version", val);
                    break;
                case "VNPAY_COMMAND":
                    Environment.SetEnvironmentVariable("Vnpay__Command", val);
                    break;
                case "VNPAY_CURR_CODE":
                    Environment.SetEnvironmentVariable("Vnpay__CurrCode", val);
                    break;
                case "VNPAY_LOCALE":
                    Environment.SetEnvironmentVariable("Vnpay__Locale", val);
                    break;

                case "PAYOS_CLIENT_ID":
                    Environment.SetEnvironmentVariable("Payos__ClientId", val);
                    break;
                case "PAYOS_API_KEY":
                    Environment.SetEnvironmentVariable("Payos__ApiKey", val);
                    break;
                case "PAYOS_CHECKSUM_KEY":
                    Environment.SetEnvironmentVariable("Payos__ChecksumKey", val);
                    break;
                case "PAYOS_RETURN_URL":
                    Environment.SetEnvironmentVariable("Payos__ReturnUrl", val);
                    break;
                case "PAYOS_CANCEL_URL":
                    Environment.SetEnvironmentVariable("Payos__CancelUrl", val);
                    break;

                case "PAYMENT_DB_CONNECTION_STRING":
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("ConnectionStrings__PaymentDb", val);
                    break;
                case "BOOKING_DB_CONNECTION_STRING":
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("ConnectionStrings__BookingDb", val);
                    break;
                case "BOOKING_GRPC_URL":
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("GrpcServices__BookingUrl", val);
                    break;
                case "BOOKING_REQUIRE_POLICY_CONSENT":
                    // Booking refuses a reservation until the lot's parking policy is accepted; empty keeps appsettings (true)
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("Booking__RequirePolicyConsent", val);
                    break;
                case "WORKFORCE_DB_CONNECTION_STRING":
                    // Workforce (shifts, attendance, payroll); empty keeps the appsettings.json connection string
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("ConnectionStrings__WorkforceDb", val);
                    break;
                case "WORKFORCE_GRPC_URL":
                    // Where Parking reaches Workforce gRPC (removes future shifts of staff taken off a lot)
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("GrpcServices__WorkforceUrl", val);
                    break;
                case "PARKING_GRPC_URL":
                    // Where Workforce reaches Parking gRPC (lots and lot staff)
                    if (!string.IsNullOrWhiteSpace(val))
                        Environment.SetEnvironmentVariable("GrpcServices__ParkingUrl", val);
                    break;
            }
        }
    }
}
