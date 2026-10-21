# Trợ lý AI Navi – phần Backend

Trợ lý AI là service riêng (repo `smart-parking-ai`), không nằm trong Backend. Backend chỉ chuyển tiếp `/api/assistant/**` từ API Gateway sang nó.

**Hướng dẫn đầy đủ** (tải model, cài Ollama, chạy assistant, dùng trên web, xử lý lỗi): `docs/HUONG_DAN_AI.md` trong repo `smart-parking-ai`.

## Những gì Backend đã có

| File | Nội dung |
|---|---|
| `src/ApiGateway/SmartParking.ApiGateway/appsettings.json` | Route `assistant-route` (`/api/assistant/{**catch-all}`) → cluster `assistant-cluster` (`http://localhost:5006`), `ActivityTimeout` 5 phút vì model chạy CPU trả lời chậm |
| `docker-compose.yml` | Gateway trong container lấy địa chỉ assistant từ biến `ASSISTANT_URL` |
| `.env.example` | `ASSISTANT_URL=http://host.docker.internal:5006` |

## Chạy

| Cách chạy BE | Cần làm |
|---|---|
| `dotnet run` | Không cần gì. Gateway ở cổng 5169 gọi `http://localhost:5006` |
| `docker compose up` | Đặt `ASSISTANT_URL` trong `.env` nếu assistant không chạy trên cùng máy. Gateway ở cổng 8080 |

Để assistant nhận ra người đã đăng nhập, chạy assistant với `Jwt__SigningKey` bằng đúng `JwtSettings:Secret` (`JWT_SECRET`) của Identity.

Không chạy assistant thì Backend vẫn bình thường; chỉ các request `/api/assistant/**` trả 502.
