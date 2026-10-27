# Đặc tả API Quản lý Tài khoản & Phân quyền (Admin User Management API Documentation)

Tài liệu này mô tả chi tiết các API, tham số, mô hình dữ liệu JSON và các quy tắc nghiệp vụ (safeguards) phục vụ tính năng **Quản lý Tài khoản & Phân quyền người dùng** trong hệ thống Smart Parking (`/api/admin/users`).

---

## 1. Thông tin chung & Bảo mật

| Thuộc tính | Giá trị / Quy tắc |
| :--- | :--- |
| **Dịch vụ sở hữu (Service)** | **`SmartParking.Identity`** |
| **Direct URL** | `http://localhost:5001/api/admin/users` |
| **Gateway URL** | `http://localhost:8080/api/admin/users` |
| **Xác thực (Auth)** | Header `Authorization: Bearer <accessToken>` |
| **Phân quyền (RBAC)** | Bắt buộc vai trò **`Admin`** (`[Authorize(Roles = Roles.Admin)]`) |
| **Phân trang mặc định** | `pageSize = 7` (tối đa 7 tài khoản trên mỗi trang) |
| **Định dạng thời gian** | Chuỗi chuẩn **ISO 8601 UTC** (`YYYY-MM-DDTHH:mm:ss.sssZ`) |

### Quy tắc an toàn bắt buộc (Safeguard Rules)
1. **Chặn tự vô hiệu hóa tài khoản (`SELF_DEACTIVATION_FORBIDDEN`):** Admin **không được phép** chuyển `isActive = false` đối với chính tài khoản đang đăng nhập. Nếu vi phạm, trả về HTTP `400 Bad Request`.
2. **Chặn tự hạ quyền Admin (`SELF_DEMOTION_FORBIDDEN`):** Admin **không được phép** tự hạ vai trò (`role`) của chính tài khoản đang đăng nhập xuống `manager`, `staff` hoặc `user`. Nếu vi phạm, trả về HTTP `400 Bad Request`.
3. **Chặn tự xóa tài khoản (`SELF_DELETION_FORBIDDEN`):** Admin **không được phép** xóa tài khoản của chính mình khi đang đăng nhập.
4. **Thu hồi phiên làm việc tức thì (Session Revocation):** Khi một tài khoản bị vô hiệu hóa (`isActive = false`) hoặc xóa, hệ thống sẽ tự động thu hồi ngay lập tức `user_session` và `refresh_token` trong Redis để kết thúc phiên đăng nhập của người dùng đó.

---

## 2. Mô hình Dữ liệu (Schemas)

### 2.1. Đối tượng Tài khoản (`ManagedUserDto`)
*(Lưu ý: Trường `lastLoginAt` đã được loại bỏ theo yêu cầu thiết kế hệ thống)*

| Trường | Kiểu dữ liệu | Bắt buộc | Mô tả |
| :--- | :--- | :---: | :--- |
| `id` | `string` | Có | Mã định danh tài khoản (Guid chuỗi) |
| `email` | `string` | Có | Địa chỉ email đăng nhập (duy nhất trong hệ thống) |
| `fullName` | `string` | Có | Họ và tên hiển thị của người dùng |
| `phoneNumber` | `string \| null` | Không | Số điện thoại liên hệ |
| `role` | `string` | Có | Vai trò phân quyền (`"admin"`, `"manager"`, `"staff"`, `"user"`) |
| `isActive` | `boolean` | Có | Trạng thái kích hoạt (`true`: Hoạt động, `false`: Vô hiệu hóa) |
| `avatarUrl` | `string \| null` | Không | URL ảnh đại diện |
| `createdAt` | `string` (ISO 8601) | Có | Thời điểm khởi tạo tài khoản |

### 2.2. Danh sách vai trò hợp lệ
- `"admin"`: Quản trị viên hệ thống (Toàn quyền quản trị)
- `"manager"`: Quản lý bãi đỗ xe và duyệt định danh phương tiện eKYC
- `"staff"`: Nhân viên vận hành, tra cứu xe và giám sát hiện trường
- `"user"`: Khách hàng sử dụng dịch vụ gửi xe

---

## 3. Danh sách các API Endpoints

### 3.1. Lấy danh sách tài khoản phân trang (Search & Filter)
- **Method:** `GET`
- **Endpoint:** `/api/admin/users`
- **Mô tả:** Lấy danh sách người dùng theo phân trang, hỗ trợ tìm kiếm theo từ khóa và lọc theo vai trò hoặc trạng thái.

#### Query Parameters:
| Tham số | Kiểu | Mặc định | Mô tả |
| :--- | :--- | :---: | :--- |
| `page` | `int` | `1` | Số thứ tự trang cần lấy (bắt đầu từ 1) |
| `pageSize` | `int` | `7` | Số lượng tài khoản mỗi trang (mặc định 7) |
| `search` | `string` | `null` | Từ khóa tìm kiếm theo họ tên, email hoặc số điện thoại |
| `role` | `string` | `"all"` | Lọc theo vai trò: `"all"`, `"admin"`, `"manager"`, `"staff"`, `"user"` |
| `status` | `string` | `"all"` | Lọc theo trạng thái: `"all"`, `"active"`, `"inactive"` |

#### Request mẫu:
```http
GET /api/admin/users?page=1&pageSize=7&role=all&status=all
Authorization: Bearer <accessToken>
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Lấy danh sách tài khoản thành công",
  "data": {
    "items": [
      {
        "id": "e9a0c8b2-3d4e-4f5a-8b6c-1d2e3f4a5b6c",
        "email": "admin@spacein.vn",
        "fullName": "System Administrator",
        "phoneNumber": "0901234567",
        "role": "admin",
        "isActive": true,
        "avatarUrl": null,
        "createdAt": "2026-01-10T08:00:00Z"
      },
      {
        "id": "a1b2c3d4-e5f6-7a8b-9c0d-1e2f3a4b5c6d",
        "email": "manager.tran@spacein.vn",
        "fullName": "Trần Văn Quản Lý",
        "phoneNumber": "0912345678",
        "role": "manager",
        "isActive": true,
        "avatarUrl": null,
        "createdAt": "2026-02-15T09:15:00Z"
      }
    ],
    "page": 1,
    "pageSize": 7,
    "totalCount": 16,
    "totalPages": 3
  }
}
```

---

### 3.2. Lấy số liệu thống kê tổng quan (KPI Cards)
- **Method:** `GET`
- **Endpoint:** `/api/admin/users/stats`
- **Mô tả:** Cung cấp số liệu tổng quan về số lượng tài khoản theo từng nhóm vai trò và trạng thái phục vụ các thẻ KPI.

#### Request mẫu:
```http
GET /api/admin/users/stats
Authorization: Bearer <accessToken>
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Lấy thống kê tài khoản thành công",
  "data": {
    "totalUsers": 16,
    "activeUsers": 13,
    "inactiveUsers": 3,
    "adminCount": 1,
    "managerCount": 3,
    "staffCount": 4,
    "customerCount": 8
  }
}
```

---

### 3.3. Lấy toàn bộ danh sách người dùng có vai trò Quản lý (Get All Managers)
- **Method:** `GET`
- **Endpoint:** `/api/admin/users/managers`
- **Mô tả:** Trả về danh sách tất cả các tài khoản có vai trò **Quản lý (`Manager`)** trong hệ thống (thường dùng để chọn phân công quản lý bãi đỗ xe hoặc giám sát vận hành).

#### Query Parameters:
| Tham số | Kiểu | Mặc định | Mô tả |
| :--- | :--- | :---: | :--- |
| `isActiveOnly` | `bool?` | `null` | Tùy chọn lọc: `true` chỉ lấy quản lý đang hoạt động; bỏ qua hoặc `null` lấy tất cả |

#### Request mẫu:
```http
GET /api/admin/users/managers?isActiveOnly=true
Authorization: Bearer <accessToken>
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Lấy danh sách quản lý thành công",
  "data": [
    {
      "id": "e9a0c8b2-3d4e-4f5a-8b6c-1d2e3f4a5b6c",
      "email": "manager.tran@spacein.vn",
      "fullName": "Trần Văn Quản Lý",
      "phoneNumber": "0912345678",
      "role": "manager",
      "isActive": true,
      "avatarUrl": null,
      "createdAt": "2026-02-15T09:15:00Z"
    },
    {
      "id": "b4c5d6e7-f8a9-0123-4567-89abcdef0123",
      "email": "manager.vu@spacein.vn",
      "fullName": "Vũ Quốc Khánh",
      "phoneNumber": "0918889900",
      "role": "manager",
      "isActive": true,
      "avatarUrl": null,
      "createdAt": "2026-02-20T10:30:00Z"
    }
  ]
}
```

---

### 3.4. Xem chi tiết thông tin 1 tài khoản
- **Method:** `GET`
- **Endpoint:** `/api/admin/users/{userId}`
- **Mô tả:** Lấy thông tin chi tiết một tài khoản bằng `Guid` hoặc địa chỉ `email`.

#### Request mẫu:
```http
GET /api/admin/users/e9a0c8b2-3d4e-4f5a-8b6c-1d2e3f4a5b6c
Authorization: Bearer <accessToken>
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Lấy thông tin hồ sơ tài khoản thành công",
  "data": {
    "id": "e9a0c8b2-3d4e-4f5a-8b6c-1d2e3f4a5b6c",
    "email": "manager.tran@spacein.vn",
    "fullName": "Trần Văn Quản Lý",
    "phoneNumber": "0912345678",
    "role": "manager",
    "isActive": true,
    "avatarUrl": null,
    "createdAt": "2026-02-15T09:15:00Z"
  }
}
```

#### Response lỗi khi không tìm thấy (`404 Not Found`):
```json
{
  "success": false,
  "message": "Không tìm thấy tài khoản người dùng: e9a0c8b2-3d4e-4f5a-8b6c-1d2e3f4a5b6c",
  "errorCode": "NOT_FOUND"
}
```

---

### 3.4. Tạo mới / Seed tài khoản với vai trò chỉ định
- **Method:** `POST`
- **Endpoint:** `/api/admin/users`
- **Mô tả:** Cho phép Admin tạo tài khoản mới với vai trò và trạng thái kích hoạt mong muốn. Tài khoản tạo bởi Admin được tự động đánh dấu đã xác thực email (`IsEmailVerified = true`).

#### Request Body:
```json
{
  "fullName": "Nguyễn Văn An",
  "email": "an.nguyen@spacein.vn",
  "phoneNumber": "0988776655",
  "password": "Password@123",
  "role": "staff",
  "isActive": true
}
```
*(Nếu `password` để trống hoặc omitted, hệ thống gán mật khẩu mặc định `"Password@123"`)*

#### Response thành công (`201 Created`):
```json
{
  "success": true,
  "message": "Tạo tài khoản mới thành công",
  "data": {
    "id": "f5e4d3c2-b1a0-9876-5432-10fedcba9876",
    "email": "an.nguyen@spacein.vn",
    "fullName": "Nguyễn Văn An",
    "phoneNumber": "0988776655",
    "role": "staff",
    "isActive": true,
    "avatarUrl": null,
    "createdAt": "2026-10-27T05:45:00Z"
  }
}
```

#### Response lỗi khi email đã tồn tại (`409 Conflict` hoặc `400 Bad Request`):
```json
{
  "success": false,
  "message": "Email address is already in use.",
  "errorCode": "AUTH_EMAIL_ALREADY_IN_USE"
}
```

---

### 3.5. Cập nhật vai trò người dùng (Update Role)
- **Method:** `PATCH`
- **Endpoint:** `/api/admin/users/{userId}/role`
- **Mô tả:** Thay đổi quyền hạn của tài khoản. Có cơ chế safeguard chặn Admin tự hạ quyền của chính mình.

#### Request Body:
```json
{
  "role": "manager"
}
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Cập nhật vai trò thành công",
  "data": {
    "id": "f5e4d3c2-b1a0-9876-5432-10fedcba9876",
    "email": "staff.le@spacein.vn",
    "fullName": "Lê Hoàng Nhân Viên",
    "phoneNumber": "0923456789",
    "role": "manager",
    "isActive": true,
    "avatarUrl": null,
    "createdAt": "2026-03-01T10:00:00Z"
  }
}
```

#### Response lỗi khi Admin tự hạ quyền của chính mình (`400 Bad Request`):
```json
{
  "success": false,
  "message": "SELF_DEMOTION_FORBIDDEN: Không thể tự hạ vai trò Admin của chính tài khoản bạn đang đăng nhập!"
}
```

---

### 3.6. Kích hoạt / Vô hiệu hóa tài khoản (Toggle Status)
- **Method:** `PATCH`
- **Endpoint:** `/api/admin/users/{userId}/status`
- **Mô tả:** Bật (`isActive = true`) hoặc tắt/khóa (`isActive = false`) tài khoản. Khi tắt tài khoản, phiên làm việc hiện tại của người dùng trong Redis sẽ bị thu hồi ngay lập tức.

#### Request Body:
```json
{
  "isActive": false
}
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Đã vô hiệu hóa tài khoản thành công",
  "data": {
    "id": "b2c3d4e5-f6a7-8901-2345-6789abcdef01",
    "email": "customer.lan@gmail.com",
    "fullName": "Hoàng Lan Phương",
    "phoneNumber": "0956789012",
    "role": "user",
    "isActive": false,
    "avatarUrl": null,
    "createdAt": "2026-06-22T08:45:00Z"
  }
}
```

#### Response lỗi khi Admin tự vô hiệu hóa chính mình (`400 Bad Request`):
```json
{
  "success": false,
  "message": "SELF_DEACTIVATION_FORBIDDEN: Không thể vô hiệu hóa tài khoản bạn đang trực tiếp đăng nhập!"
}
```

---

### 3.7. Xóa tài khoản người dùng
- **Method:** `DELETE`
- **Endpoint:** `/api/admin/users/{userId}`
- **Mô tả:** Xóa vĩnh viễn tài khoản người dùng và thu hồi phiên đăng nhập tương ứng trong Redis. Chặn Admin tự xóa chính tài khoản đang đăng nhập.

#### Request mẫu:
```http
DELETE /api/admin/users/b2c3d4e5-f6a7-8901-2345-6789abcdef01
Authorization: Bearer <accessToken>
```

#### Response thành công (`200 OK`):
```json
{
  "success": true,
  "message": "Đã xóa tài khoản người dùng thành công"
}
```

#### Response lỗi khi Admin tự xóa tài khoản của chính mình (`400 Bad Request`):
```json
{
  "success": false,
  "message": "SELF_DELETION_FORBIDDEN: Không thể xóa tài khoản bạn đang trực tiếp đăng nhập!"
}
```

