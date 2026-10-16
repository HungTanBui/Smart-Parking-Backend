# SmartParking.Identity.Tests

Integration test cho Identity Service (xUnit + `WebApplicationFactory`). Test chạy Identity.API thật trong bộ nhớ, gọi HTTP vào các endpoint `/api/auth/*` và `/api/user/*`, rồi kiểm tra kết quả trong DB và Redis.

Phạm vi: đăng nhập Google (tạo mới, liên kết trùng email, tài khoản bị khóa, token lỗi, thiếu Client ID), tài khoản không mật khẩu (login, đổi mật khẩu, quên/đặt lại mật khẩu), một phiên duy nhất, refresh token và luồng đăng ký/đăng nhập cũ.

## Yêu cầu

- **.NET SDK 10**.
- **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`, cài kèm Visual Studio hoặc SQL Server Express LocalDB).
  - Test dùng DB riêng `SmartParking_Identity_Tests`, tự xóa và tạo lại (migrate + seed) mỗi lần chạy.
  - Test **không** dùng DB `SmartParking_Identity` trong `.env`. Nếu kết nối không trỏ tới `SmartParking_Identity_Tests`, test sẽ dừng ngay và không xóa gì.
- **Redis** tại `localhost:6379` (ví dụ container `smartparking-redis`), dùng **database 15**, được xóa sạch khi bắt đầu chạy test.
  - Dữ liệu phiên của app đang chạy (db 0) không bị ảnh hưởng.
  - Không có Redis thì test vẫn chạy: service tự chuyển sang lưu phiên/OTP trong bộ nhớ (in-memory).
- **Không cần** Google Client ID, Internet hay SMTP: Google ID token được thay bằng `FakeGoogleTokenValidator`, email OTP được bắt bởi `FakeEmailService`.

## Chạy test

Từ thư mục `smart-parking-backend/`:

```bash
dotnet test tests/SmartParking.Identity.Tests
```

Chạy một nhóm test:

```bash
dotnet test tests/SmartParking.Identity.Tests --filter "FullyQualifiedName~GoogleLoginTests"
```

## Lưu ý: lỗi khóa DLL (MSB3027 / MSB3021)

Nếu Identity.API hoặc ApiGateway đang chạy (`dotnet run`), build sẽ báo lỗi kiểu `Could not copy ... The file is locked by: "SmartParking.Identity.API"` vì DLL trong `bin/` đang được dùng.

Có hai cách:

1. Tắt Identity.API / ApiGateway rồi chạy lại `dotnet test`.
2. Giữ app chạy và build test ra thư mục khác:

```bash
dotnet test tests/SmartParking.Identity.Tests --artifacts-path ../.test-artifacts
```

## Cấu trúc

| File | Nội dung |
|---|---|
| `Infrastructure/IdentityApiFactory.cs` | Khởi tạo API với LocalDB, Redis db 15, fake Google và fake email |
| `Infrastructure/ApiTestBase.cs` | Hàm gọi API, đăng ký/đăng nhập, truy vấn DB dùng chung |
| `GoogleLoginTests.cs` | Đăng nhập Google: tạo mới, liên kết, hoa/thường, bị khóa, email chưa xác minh, token lỗi, tài khoản không mật khẩu |
| `GoogleConfigurationTests.cs` | Validator Google thật: thiếu Client ID, token rác |
| `GoogleAccountPasswordResetTests.cs` | Tài khoản Google: quên/đặt lại mật khẩu, đăng nhập và đổi mật khẩu |
| `SessionAndLegacyFlowTests.cs` | Một phiên duy nhất, refresh token, luồng đăng ký/đăng nhập/profile cũ |
