# Kế hoạch: tính lương (payroll) cho nhân viên và quản lý bãi xe

Ngày lập: 11/11/2026. Mốc code: `smart-parking-backend` `feature/Implementation_Sprint4` `83320ae`.

> Đây là kế hoạch kỹ thuật cho đồ án, **không phải tư vấn pháp lý**. Số liệu luật lấy từ văn bản và các trang tra cứu pháp luật (nguồn ở mục 12). Những chỗ đánh dấu ⚠ cần đối chiếu văn bản gốc trước khi dùng thật. Mọi con số luật được thiết kế thành **tham số có ngày hiệu lực**, nên luật đổi thì chỉ cập nhật bảng, không phải sửa code.

---

## 0. Tóm tắt
- **Hiện có:** chấm công theo ca. Có phút làm, phút làm đêm, đi trễ, về sớm, vắng, thiếu giờ ra, khóa kỳ công, xuất CSV.
- **Cần thêm:**
  - Hồ sơ lương theo từng người: loại hợp đồng, bậc lương, lương cơ bản, phụ cấp, người phụ thuộc.
  - Làm thêm giờ, ngày lễ, nghỉ phép.
  - Bộ tính lương: gross, bảo hiểm, thuế TNCN, net.
  - Thưởng, khấu trừ, phiếu lương, quy trình duyệt và chốt.
- **Kiến trúc đề xuất:** **Payroll Service riêng** (DB riêng, dữ liệu nhạy cảm). Payroll đọc kỳ công đã khóa từ Parking qua gRPC. Đi đúng hướng microservice như kế hoạch tách Booking.
- **Ước lượng:** khoảng 15–20 ngày công, chia 6 giai đoạn (mục 10).

---

## 1. Hiện trạng chấm công (đầu vào cho lương)

| Có sẵn trong Parking | Ghi chú |
|---|---|
| `Shift` (giờ bắt đầu và kết thúc, giờ nghỉ cố định, `PaidMinutes`, ca qua đêm) | Ca sáng 06–14, chiều 14–22, tối 19–02 trong dữ liệu mẫu |
| `ShiftAssignment` (người, ngày, ca, vị trí) | |
| `Attendance` (giờ vào, giờ ra, khuôn mặt, vị trí, trạng thái duyệt) | |
| `AttendanceCorrection`, `AttendanceChangeLog` | đơn sửa công và lịch sử sửa |
| `AttendancePeriodLock` (bãi, từ ngày, đến ngày) | khóa kỳ công, dùng làm mốc chốt lương |
| `StaffAttendanceSummaryDto`: `Shifts, WorkedMinutes, NightMinutes, LateCount, EarlyLeaveCount, AbsentCount, MissingClockOutCount, PendingCount` | đã có phút làm đêm (22h–6h) |

**Còn thiếu để tính lương đúng luật:**
1. **Làm thêm giờ (OT):** chưa có khái niệm, chưa có đơn hay phê duyệt OT. Hiện mọi phút làm đều coi như nhau.
2. **Loại ngày:** chưa phân biệt ngày thường, ngày nghỉ hằng tuần, ngày lễ/Tết.
3. **Nghỉ có lương:** chưa có phép năm, nghỉ lễ, nghỉ việc riêng có lương.
4. **Hồ sơ lương:** chưa có lương, bậc, phụ cấp, hợp đồng, người phụ thuộc, tài khoản nhận lương.
5. **Vùng lương tối thiểu theo bãi:** chưa có.

---

## 2. Căn cứ pháp luật (hiện hành tháng 11/2026)

### 2.1. Bộ luật Lao động 2019 (45/2019/QH14) và Nghị định 145/2020/NĐ-CP
| Nội dung | Quy định | Ảnh hưởng tới hệ thống |
|---|---|---|
| Cấu thành tiền lương (Điều 90) | Mức lương theo công việc/chức danh + **phụ cấp lương** + các **khoản bổ sung** khác; không thấp hơn **lương tối thiểu** | Phiếu lương chia rõ 3 nhóm; kiểm tra sàn lương tối thiểu |
| Thang, bảng lương (Điều 93) | DN tự xây thang, bảng lương, định mức lao động | Bảng **bậc lương** theo chức danh (nhân viên, trưởng ca, quản lý) |
| Trả lương bình đẳng (Điều 90, 94) | Cùng giá trị công việc thì trả lương ngang nhau, không phân biệt giới | Lương theo bậc, không theo từng người tùy tiện |
| Bảng kê trả lương (Điều 95) | Mỗi lần trả lương phải **thông báo bảng kê** cho NLĐ: tiền lương, làm thêm, làm đêm, nội dung và số tiền bị khấu trừ | **Phiếu lương** chi tiết cho nhân viên xem và tải |
| Hình thức trả lương (Điều 96) | Theo thời gian, sản phẩm hoặc khoán; tiền mặt hoặc chuyển khoản | Dự án dùng **lương theo thời gian** (tháng, giờ) |
| Kỳ hạn trả (Điều 97) | Lương tháng trả 1 lần/tháng hoặc nửa tháng/lần. Trả chậm quá 15 ngày phải đền bù theo lãi suất | Kỳ lương theo tháng, ghi ngày trả dự kiến |
| **Làm thêm giờ** (Điều 98) | Ít nhất **150%** ngày thường, **200%** ngày nghỉ hằng tuần, **300%** ngày lễ/Tết/nghỉ có hưởng lương (chưa kể lương ngày lễ với NLĐ hưởng lương theo ngày) | Hệ số OT theo loại ngày |
| **Làm việc ban đêm** (Điều 98, 106) | Giờ đêm 22h–6h; trả thêm ít nhất **30%** | Đã có `NightMinutes`, giờ chỉ cần áp hệ số |
| **Làm thêm vào ban đêm** (Điều 98, NĐ 145 Điều 57) | Ngoài 150/200/300% và 30%, trả thêm **20%** lương giờ ban ngày của ngày tương ứng | Công thức ở mục 4.3 |
| Giới hạn OT (Điều 107) | Có sự đồng ý của NLĐ. Không quá 50% giờ bình thường/ngày; **40 giờ/tháng**; **200 giờ/năm** (300 giờ với một số ngành) | Chặn hoặc cảnh báo khi duyệt OT vượt mức |
| Giờ làm (Điều 105) | Bình thường ≤ 8 giờ/ngày, ≤ 48 giờ/tuần | Đối chiếu khi xếp ca |
| Nghỉ giữa giờ (Điều 109) | ≥ 30 phút; ca đêm ≥ 45 phút | Đã có giờ nghỉ cố định theo ca; kiểm tra độ dài khi tạo ca |
| Nghỉ chuyển ca, hằng tuần (Điều 110, 111) | ≥ 12 giờ giữa 2 ca; ≥ 24 giờ liên tục mỗi tuần | Cảnh báo khi xếp lịch (đã có màn lịch) |
| **Nghỉ lễ, Tết** (Điều 112) | 11 ngày hưởng nguyên lương (Tết Dương lịch, 5 ngày Tết Âm lịch, Giỗ Tổ, 30/4, 1/5, 2 ngày Quốc khánh) ⚠ đối chiếu lịch nghỉ do Chính phủ công bố hằng năm | **Lịch ngày lễ** theo năm |
| **Phép năm** (Điều 113, 114) | 12 ngày/năm làm đủ 12 tháng, tính theo tỷ lệ nếu chưa đủ; thêm 1 ngày mỗi 5 năm | Số dư phép, đơn nghỉ phép có lương |
| Nghỉ việc riêng có lương (Điều 115) | Kết hôn 3 ngày, con kết hôn 1 ngày, cha/mẹ/vợ/chồng/con mất 3 ngày | Loại nghỉ có lương |
| Lương thử việc (Điều 26) | Ít nhất **85%** lương của công việc đó | Hệ số thử việc trong hồ sơ |
| Khấu trừ lương (Điều 102) | Chỉ trừ để bồi thường thiệt hại (Điều 129); **không quá 30%** lương thực trả hằng tháng sau khi trừ bảo hiểm và thuế | Chặn khấu trừ vượt 30% |
| **Cấm phạt tiền, cắt lương** thay xử lý kỷ luật (Điều 127) | Không được phạt tiền vì đi trễ hay về sớm | Đi trễ chỉ **không trả cho thời gian không làm**, không có khoản "phạt" |
| Thưởng (Điều 104) | DN tự quyết, có **quy chế thưởng** công bố công khai; lương tháng 13 không bắt buộc | Bảng loại thưởng do DN cấu hình |
| Ngừng việc (Điều 99) | Do lỗi NSDLĐ thì trả đủ lương; các trường hợp khác theo thỏa thuận và luật | Chưa làm ở bản đầu, ghi nhận để mở rộng |

### 2.2. Lương tối thiểu vùng (Nghị định 293/2025/NĐ-CP, từ 01/01/2026)
| Vùng | Tháng | Giờ |
|---|---|---|
| I | 5.310.000 đ | 25.500 đ |
| II | 4.730.000 đ | 22.700 đ |
| III | 4.140.000 đ | 20.000 đ |
| IV | 3.700.000 đ | 17.800 đ |

- Vùng xác định theo **địa bàn hành chính nơi làm việc** (phụ lục của nghị định, theo đơn vị hành chính mới sau sắp xếp). Vì vậy **mỗi bãi xe gán một vùng**.
- Lương theo giờ của lao động bán thời gian không được thấp hơn **lương tối thiểu giờ**.

### 2.3. Bảo hiểm bắt buộc (Luật BHXH 2024 số 41/2024/QH15, hiệu lực 01/7/2025; Luật Việc làm 2025 số 74/2025/QH15, hiệu lực 01/01/2026)
| Khoản | Người lao động | Doanh nghiệp |
|---|---|---|
| BHXH hưu trí, tử tuất | 8% | 14% |
| BHXH ốm đau, thai sản | — | 3% |
| BHXH tai nạn lao động, bệnh nghề nghiệp | — | 0,5% |
| BHYT | 1,5% | 3% |
| BHTN | 1% | 1% |
| **Cộng** | **10,5%** | **21,5%** |
| Kinh phí công đoàn (Luật Công đoàn 2024) | — | 2% quỹ lương đóng BHXH ⚠ |

- **Tiền lương làm căn cứ đóng:** mức lương + phụ cấp lương + khoản bổ sung xác định được số tiền cụ thể, trả thường xuyên mỗi kỳ. **Không** tính các chế độ phúc lợi và thưởng (theo Luật BHXH 2024 và văn bản hướng dẫn ⚠). Vì vậy **mỗi loại phụ cấp hay thưởng cần cờ "tính đóng BH"**.
- **Sàn:** không thấp hơn lương tối thiểu vùng (với người làm toàn thời gian).
- **Trần BHXH, BHYT:** 20 × **mức tham chiếu**. Mức tham chiếu là 2.340.000 đ (tới 30/6/2026) và **2.530.000 đ từ 01/7/2026** (Nghị định 161/2026/NĐ-CP), nên trần là 46.800.000 đ, rồi 50.600.000 đ.
- **Trần BHTN:** ⚠ trước đây là 20 × lương tối thiểu vùng. Cần đối chiếu Luật Việc làm 2025 và Nghị định 374/2025/NĐ-CP.
- **Đối tượng:** hợp đồng từ **1 tháng** trở lên. Người làm **không trọn thời gian** cũng thuộc diện bắt buộc nếu tiền lương tháng ≥ mức thấp nhất làm căn cứ đóng (Luật BHXH 2024).

### 2.4. Thuế TNCN (Luật Thuế TNCN số 109/2025/QH15, thông qua 10/12/2025, hiệu lực 01/7/2026; quy định về tiền lương áp dụng từ kỳ tính thuế 2026 ⚠ đối chiếu điều khoản chuyển tiếp)
- **Giảm trừ gia cảnh** (Nghị quyết 110/2025/UBTVQH15, từ kỳ tính thuế 2026): bản thân **15.500.000 đ/tháng**, mỗi người phụ thuộc **6.200.000 đ/tháng**.
- **Biểu thuế lũy tiến 5 bậc** (Điều 9), theo thu nhập tính thuế mỗi tháng:

| Bậc | Thu nhập tính thuế/tháng | Thuế suất |
|---|---|---|
| 1 | đến 10 triệu | 5% |
| 2 | trên 10 đến 30 triệu | 10% |
| 3 | trên 30 đến 60 triệu | 20% |
| 4 | trên 60 đến 100 triệu | 30% |
| 5 | trên 100 triệu | 35% |

- **Thu nhập tính thuế** = thu nhập chịu thuế − bảo hiểm bắt buộc phần NLĐ − giảm trừ gia cảnh (− từ thiện, quỹ hưu trí tự nguyện nếu có).
- **Khoản không tính hoặc miễn** (⚠ đối chiếu văn bản hướng dẫn luật mới):
  - Phần lương làm thêm giờ, làm đêm **cao hơn** lương giờ bình thường được **miễn**. Chỉ phần 100% chịu thuế.
  - Tiền ăn giữa ca: hiện thường dùng mức trần chi bằng tiền 730.000 đ/tháng ⚠.
  - Đồng phục bằng tiền: trần 5.000.000 đ/năm ⚠.
- **Khấu trừ tại nguồn:**
  - Cá nhân cư trú có HĐLĐ từ 3 tháng: khấu trừ theo biểu lũy tiến.
  - HĐ dưới 3 tháng hoặc không có HĐ: khấu trừ 10% khi trả từ 2.000.000 đ/lần trở lên (cho phép cam kết theo mẫu nếu thu nhập dưới ngưỡng) ⚠ kiểm tra ngưỡng theo luật mới.
- DN phải cấp **chứng từ khấu trừ thuế** (điện tử) khi NLĐ yêu cầu, và quyết toán thay khi được ủy quyền. Hệ thống xuất được số liệu tổng hợp cả năm.

### 2.5. Bảo vệ dữ liệu cá nhân và lưu trữ
- **Luật Bảo vệ dữ liệu cá nhân 2025** (91/2025/QH15, hiệu lực 01/01/2026): lương, tài khoản ngân hàng, người phụ thuộc, mã số thuế là dữ liệu cá nhân, phần tài chính thuộc nhóm nhạy cảm ⚠. Yêu cầu:
  - Phân quyền chặt.
  - Mã hóa số tài khoản và mã số thuế (dùng lại cách AES-GCM như mẫu khuôn mặt).
  - Ghi nhật ký truy cập.
  - Thu thập tối thiểu.
- **Luật Kế toán 2015:** bảng lương là chứng từ kế toán, lưu **tối thiểu 10 năm** ⚠. Không xóa bảng lương đã chốt; sai thì điều chỉnh ở kỳ sau.

---

## 3. Đối tượng, hợp đồng và cấp bậc

| Loại hợp đồng | Cách trả | Bảo hiểm | Thuế |
|---|---|---|---|
| Toàn thời gian, xác định hoặc không xác định thời hạn | Lương tháng theo ngày công | Bắt buộc | Lũy tiến |
| Bán thời gian (≥ 1 tháng) | Đơn giá giờ × giờ làm (≥ lương tối thiểu giờ) | Bắt buộc nếu lương tháng ≥ mức thấp nhất làm căn cứ đóng | Lũy tiến nếu HĐ ≥ 3 tháng, còn lại 10% |
| Thử việc | ≥ 85% lương chính thức | Không (chưa có HĐLĐ) ⚠ | 10% nếu ≥ 2 triệu/lần, hoặc cam kết |
| Thời vụ < 1 tháng | Đơn giá giờ hoặc ngày | Không | 10% |

**Bảng bậc lương** (thang, bảng lương do DN xây, Điều 93). Gợi ý dữ liệu mẫu:

| Chức danh | Bậc | Lương tháng (vùng I) | Phụ cấp chức vụ |
|---|---|---|---|
| Nhân viên bãi | 1 / 2 / 3 | 6,0 / 6,8 / 7,6 triệu | — |
| Trưởng ca | 1 / 2 | 9,0 / 10,0 triệu | 1,0 triệu |
| Quản lý bãi (Manager) | 1 / 2 / 3 | 15 / 18 / 22 triệu | 3,0 triệu |

- Mức lương bậc 1 phải ≥ lương tối thiểu vùng của bãi. Hệ thống kiểm tra khi lưu.
- **Manager cũng là người lao động**: tính lương, BH, thuế y như nhân viên. Khác ở chỗ có phụ cấp chức vụ và người lập lương cho họ (mục 7).

---

## 4. Công thức tính

### 4.1. Lương theo thời gian
- **Ngày công chuẩn của tháng (N):** DN chọn 1 trong 2 cách và ghi vào quy chế:
  - (a) số ngày làm việc theo lịch của tháng (trừ ngày nghỉ hằng tuần);
  - (b) cố định 26 ngày.

  Hệ thống cho cấu hình, mặc định là (a).
- **Lương ngày** = (lương tháng + phụ cấp tính theo ngày công) / N.
- **Lương giờ** = lương ngày / 8, dùng cho OT và làm đêm.
- **Lương theo công thực tế** = lương ngày × (số ngày công thực tế + ngày lễ + ngày nghỉ có lương).
  - Ngày công thực tế = tổng `WorkedMinutes` đã duyệt / (`PaidMinutes` chuẩn của ca).
  - Đi trễ, về sớm đã tự giảm `WorkedMinutes`, không cần "phạt" thêm (Điều 127).
- **Bán thời gian:** đơn giá giờ × giờ làm bình thường.

### 4.2. Phân loại phút làm (phần Parking phải bổ sung)
Mỗi bản ghi công cần tách ra:

| Loại | Điều kiện |
|---|---|
| Phút làm bình thường | Trong giờ ca chuẩn, không phải ngày lễ hay ngày nghỉ tuần |
| Phút làm đêm (bình thường) | Phần thuộc 22h–6h của phút bình thường (đã có `NightMinutes`) |
| Phút OT | Ngoài giờ ca chuẩn **và có phê duyệt OT**, hoặc toàn bộ ca rơi vào ngày nghỉ tuần hay ngày lễ |
| Loại ngày của phút OT | ngày thường / nghỉ tuần / lễ |
| Phút OT ban đêm | Phần OT thuộc 22h–6h |

### 4.3. Hệ số (tham số, mức tối thiểu theo luật)
| Trường hợp | Hệ số trên lương giờ |
|---|---|
| Làm đêm trong giờ bình thường | 100% + **30%** |
| OT ban ngày, ngày thường | **150%** |
| OT ban ngày, nghỉ hằng tuần | **200%** |
| OT ban ngày, lễ/Tết | **300%** (với NLĐ lương tháng, ngày lễ vẫn hưởng nguyên lương ngoài khoản này) |
| OT ban đêm (NĐ 145 Điều 57) | hệ số OT + 30% + 20% × hệ số ban ngày của ngày đó: ngày thường 150 + 30 + 20%×150 = **210%**; nghỉ tuần 200 + 30 + 20%×200 = **270%**; lễ 300 + 30 + 20%×300 = **390%** |

**Phần chịu thuế của OT/đêm:** chỉ phần 100% lương giờ. Phần vượt (50%, 100%, 200%, 30%…) được miễn thuế.

### 4.4. Phụ cấp và khoản bổ sung (danh mục cấu hình được)
| Mã | Tên | Cách tính | Tính đóng BH | Chịu thuế TNCN |
|---|---|---|---|---|
| `POSITION` | Phụ cấp chức vụ (trưởng ca, quản lý) | cố định/tháng | Có | Có |
| `RESPONSIBILITY` | Phụ cấp trách nhiệm | cố định/tháng | Có | Có |
| `HAZARD` | Phụ cấp môi trường (bãi ngầm: khí thải, tiếng ồn) | cố định/tháng | Có | Có |
| `SENIORITY` | Phụ cấp thâm niên | % lương theo năm làm | Có | Có |
| `MEAL` | Tiền ăn giữa ca | theo ngày công | Không | Miễn tới mức trần ⚠ |
| `PHONE`, `FUEL` | Điện thoại, xăng xe | khoán/tháng | Không ⚠ | Theo quy chế, có hóa đơn hoặc khoán ⚠ |
| `ATTENDANCE` | Chuyên cần (không trễ, không vắng trong tháng) | cố định, có điều kiện | Không (khoản thưởng) ⚠ | Có |
| `UNIFORM` | Đồng phục bằng tiền | theo năm | Không | Miễn tới 5 triệu/năm ⚠ |

Mỗi khoản có các cờ `insurable`, `taxable`, `exemptCap` và **ngày hiệu lực**.

### 4.5. Thưởng
- Danh mục thưởng do DN cấu hình (Điều 104):
  - **Thưởng hiệu suất** (Manager chấm theo tháng, có trần);
  - **Thưởng lễ/Tết**;
  - **Tháng 13** (theo số tháng làm việc trong năm);
  - **Thưởng doanh thu bãi** cho Manager. Cần số liệu doanh thu từ Payment (hiện dashboard trả `Revenue: null`, xem lỗi L13 trong bản bàn giao).
- Thưởng chịu thuế TNCN, không tính đóng BH ⚠.

### 4.6. Bảo hiểm, thuế, net
```
Lương đóng BH   = clamp(mức lương + phụ cấp có cờ insurable, sàn = LTTV vùng, trần = 20 × mức tham chiếu)
                  (BHTN dùng trần riêng ⚠)
BH NLĐ          = BHXH 8% + BHYT 1,5% + BHTN 1%   (mỗi khoản trên căn cứ và trần của nó)
BH DN           = 17,5% + 3% + 1%; KPCĐ 2%
Thu nhập chịu thuế = tổng thu nhập − khoản miễn (phần OT/đêm vượt, ăn ca ≤ trần, đồng phục ≤ trần…)
Thu nhập tính thuế = max(0, chịu thuế − BH NLĐ − 15,5tr − 6,2tr × số người phụ thuộc)
Thuế TNCN       = biểu lũy tiến 5 bậc (hoặc 10% với HĐ < 3 tháng / không HĐ)
Khấu trừ khác   = tạm ứng + bồi thường (≤ 30% lương thực trả sau BH, thuế)
Net             = tổng thu nhập − BH NLĐ − thuế − khấu trừ khác
Chi phí DN      = tổng thu nhập + BH DN + KPCĐ
```
**Làm tròn:** tính bằng `decimal`, làm tròn về **đồng** ở từng dòng của phiếu lương. Thuế làm tròn theo hướng dẫn cơ quan thuế ⚠. Có test cho làm tròn.

### 4.7. Ví dụ (vùng I, tháng 12/2026, mức tham chiếu 2.530.000)
**Nhân viên bậc 3**, toàn thời gian, không có người phụ thuộc, đủ công:
- Lương 7.600.000 + phụ cấp trách nhiệm 500.000 + ăn ca 730.000.
- Căn cứ đóng BH = 8.100.000 (≥ 5.310.000).
- BH NLĐ = 10,5% = 850.500.
- Chịu thuế = 8.100.000 (ăn ca miễn). Tính thuế = 8.100.000 − 850.500 − 15.500.000 < 0, nên **thuế 0**.
- **Net = 8.830.000 − 850.500 = 7.979.500**.
- Chi phí DN = 8.830.000 + 21,5% × 8.100.000 + 2% × 8.100.000 = **10.733.500**.

**Quản lý bãi bậc 2**, 1 người phụ thuộc:
- Lương 18.000.000 + phụ cấp chức vụ 3.000.000 = 21.000.000.
- BH NLĐ = 2.205.000.
- Tính thuế = 21.000.000 − 2.205.000 − 15.500.000 − 6.200.000 < 0, nên **thuế 0**.
- **Net = 18.795.000**.
- Nếu không có người phụ thuộc: tính thuế = 3.295.000, thuế 5% = 164.750, net = 18.630.250.

**OT:** nhân viên trên có lương giờ ≈ 8.100.000 / 26 / 8 = 38.942 (nếu chọn N = 26).
- 2 giờ OT tối ngày thường lúc 22h–24h = 2 × 38.942 × 210% = 163.556.
- Trong đó chịu thuế = 2 × 38.942 = 77.884, miễn thuế = 85.672.

---

## 5. Kiến trúc

**Payroll Service riêng** (`src/Services/Payroll`, REST 5010, gRPC 5110, DB `SmartParking_Payroll`). Lý do:
- Lương là ngữ cảnh nghiệp vụ khác hẳn bãi xe.
- Dữ liệu nhạy cảm, cần cô lập quyền và DB.
- Đúng hướng microservice nhóm đang muốn (giống tách Booking).

```
Parking (chấm công) ──gRPC──► Payroll ◄──gRPC── Identity (họ tên, email, vai trò)
   kỳ công đã khóa, phút theo loại        │
                                          ├──► Notification (báo phiếu lương mới)
                                          └──► (sau này) Payment: doanh thu bãi cho thưởng Manager
```

**Parking cần bổ sung** (nhánh shift của Lộc):
1. **OT:** `OvertimeRequest` (người, ngày, từ, đến, lý do, trạng thái, người duyệt). Kiểm tra trần 40 giờ/tháng và 200 giờ/năm khi duyệt.
2. **Lịch ngày lễ:** bảng `PublicHoliday` (ngày, tên, năm) và cấu hình ngày nghỉ hằng tuần của từng nhân viên. Có thể đặt ở Payroll rồi để Parking đọc, hoặc ngược lại. Đề xuất đặt ở **Payroll** để giữ cùng các tham số luật.
3. **Nghỉ có lương:** `LeaveRequest` (phép năm, việc riêng có lương, không lương), số dư phép.
4. **Tách phút** theo mục 4.2 khi tính tổng kỳ công.
5. **gRPC** `GetLockedPeriodWork(lotId, from, to)`: trả từng nhân viên với các nhóm phút, số ngày công, vắng, ngày nghỉ có lương. Chỉ trả khi kỳ **đã khóa**.

**Payroll có:**
| Bảng | Nội dung |
|---|---|
| `StatutoryParameter` | lương tối thiểu theo vùng, mức tham chiếu, tỷ lệ BH, trần, giảm trừ gia cảnh, **biểu thuế**, hệ số OT/đêm. Mỗi dòng có `EffectiveFrom`/`EffectiveTo` |
| `LotRegion` | bãi → vùng I–IV, có ngày hiệu lực |
| `PayGrade` | chức danh, bậc, lương tháng hoặc đơn giá giờ |
| `AllowanceType`, `BonusType` | danh mục, cờ BH/thuế/trần miễn |
| `SalaryProfile` | người → loại HĐ, ngày bắt đầu và kết thúc HĐ, thử việc, bậc, phụ cấp riêng, số người phụ thuộc, cư trú thuế, **MST và tài khoản ngân hàng mã hóa**; có ngày hiệu lực |
| `PayrollPeriod` | tháng, bãi, trạng thái `Draft → Calculated → Approved → Finalized → Paid` |
| `Payslip`, `PayslipLine` | mỗi người một phiếu; mỗi dòng: mã thành phần, số lượng, đơn giá, hệ số, thành tiền, cờ BH/thuế |
| `PayrollAdjustment` | truy lĩnh / truy thu cho kỳ sau, tạm ứng, bồi thường |
| `PayrollAuditLog` | ai xem, sửa, duyệt cái gì, lúc nào |

**Tính lương** là một lớp thuần (`PayrollCalculator`): nhận đầu vào (công, hồ sơ, tham số theo ngày) và trả về các dòng phiếu lương. Lớp này không gọi DB hay mạng, nên test được đầy đủ.

---

## 6. Quy trình một kỳ lương
1. **Manager khóa kỳ công** (đã có).
2. **Manager tạo kỳ lương** của bãi. Payroll gọi Parking lấy công đã khóa, rồi tính ra **bảng nháp**.
3. Manager **xem, nhập thưởng hiệu suất, tạm ứng, khấu trừ** (có kiểm tra trần 30%), rồi bấm tính lại.
4. **Manager duyệt** bảng lương của bãi mình. Sau khi duyệt, khóa sửa (muốn sửa thì mở lại về nháp).
5. **Manager chốt (Finalize).** Phiếu lương hiện cho nhân viên và gửi thông báo. Xuất:
   - **bảng lương** (Excel/CSV);
   - **file chuyển khoản** (CSV theo mẫu ngân hàng, demo);
   - **tổng hợp BH** (D02-TS ⚠ chỉ xuất số liệu);
   - **tổng hợp thuế** theo tháng/quý.
6. **Manager đánh dấu đã trả** (ghi ngày trả). Sai sót phát hiện sau chốt thì tạo **điều chỉnh** ở kỳ sau, không sửa phiếu cũ.
7. **Cuối năm:** tổng hợp thu nhập, thuế đã khấu trừ, BH theo từng người, phục vụ quyết toán và chứng từ khấu trừ.

---

## 7. Phân quyền
| Vai trò | Được làm |
|---|---|
| Staff | Xem và tải **phiếu lương của mình**; xem số dư phép; gửi đơn nghỉ và đơn OT |
| Manager | Tự vận hành lương **nhân viên bãi mình**: lập, tính, nhập thưởng hiệu suất, tạm ứng, khấu trừ; **duyệt, mở lại, chốt, đánh dấu đã trả**; duyệt OT, đơn nghỉ, đổi ca của bãi mình. Quản lý **bậc lương của bãi**, **vùng lương** và **ngày nghỉ tuần** (ghi lại ai đổi), thêm **ngày nghỉ riêng của bãi**. Không thấy bãi khác |
| Admin (quản trị hệ thống) | Cấu hình **tham số luật** và **ngày lễ quốc gia**. Không đọc bảng lương, phiếu lương, bậc lương hay vùng lương của bãi |

Quyết định 2026-11-18: mỗi bãi do quản lý bãi đó tự vận hành, admin chỉ quản lý hệ thống. Vì vậy hệ thống không còn
lập lương cho Manager (bỏ bậc lương quản lý, hồ sơ lương và kỳ lương của Manager).

Quyết định 2026-11-19: lương là việc kinh doanh và dữ liệu cá nhân của bãi, nên admin bỏ hẳn quyền xem bảng lương các
bãi. Mỗi bãi có thang lương riêng: lần đầu manager mở bậc lương, hệ thống chép thang mặc định (5 bậc) cho bãi và chuyển
hồ sơ lương của nhân viên bãi sang bản chép. Bậc lương đang dùng phải không thấp hơn lương tối thiểu vùng của bãi.
Ngày lễ quốc gia do luật quy định nên vẫn ở admin; manager chỉ thêm được ngày nghỉ có lương riêng của bãi (tính lương như
ngày lễ) và không xoá được ngày lễ quốc gia.

Mọi lần xem phiếu lương của người khác đều ghi audit. Số tài khoản và MST chỉ hiện 4 số cuối.

---

## 8. API (Payroll, tóm tắt)
- `GET/PUT /admin/payroll/parameters` (theo ngày hiệu lực), `/admin/payroll/grades`, `/admin/payroll/allowance-types`, `/admin/payroll/bonus-types`, `/admin/payroll/holidays`, `/admin/payroll/lot-regions`
- `GET/PUT /payroll/profiles/{staffUserId}` (Manager: chỉ nhân viên bãi mình; Admin: tất cả)
- `POST /manager/parking-lots/{lotId}/payroll-periods` (tạo + tính), `GET …/{periodId}`, `POST …/{periodId}/recalculate`, `PUT …/{periodId}/payslips/{id}/adjustments`
- `POST /admin/payroll-periods/{id}/approve | finalize | mark-paid`
- `GET …/{periodId}/export?type=payroll|bank|insurance|tax`
- `GET /staff/payslips`, `GET /staff/payslips/{id}`, `GET /staff/payslips/{id}/pdf`
- Phần Parking: `POST/GET /staff/overtime-requests`, `/staff/leave-requests`; Manager duyệt; gRPC `GetLockedPeriodWork`

Theo quy ước nhóm: `ApiResponse`, mã lỗi chung, xung đột và dữ liệu sai trả **400**, phân trang `PagedResult`.

## 9. Giao diện (FE)
- **Manager, tab "Lương"** (trong "Ca & chấm công"):
  - danh sách kỳ;
  - bảng lương nháp (mỗi người một dòng: công, OT, phụ cấp, thưởng, BH, thuế, net);
  - bấm vào người để xem phiếu chi tiết;
  - nhập thưởng và tạm ứng;
  - gửi duyệt.
- **Admin:**
  - cấu hình bậc lương, phụ cấp, thưởng, tham số luật (có ngày hiệu lực), lịch lễ, vùng của bãi;
  - duyệt và chốt;
  - xuất file.
- **Staff, tab "Phiếu lương"** (trong "Ca làm"): danh sách tháng, phiếu chi tiết theo Điều 95, tải PDF.
- **Đơn OT và đơn nghỉ:** nhân viên gửi, Manager duyệt.

---

## 10. Giai đoạn và ước lượng
| GĐ | Nội dung | Công |
|---|---|---|
| 1 | Dựng Payroll Service (khung, DB, auth, gRPC, compose); bảng tham số luật có ngày hiệu lực + dữ liệu mẫu 2026; vùng của bãi; bậc lương; hồ sơ lương (mã hóa MST và tài khoản) | 3 ngày |
| 2 | `PayrollCalculator` thuần + **test vàng** theo các ví dụ mục 4.7 và các trường hợp biên: sàn, trần, thử việc 85%, bán thời gian, HĐ < 3 tháng 10%, người phụ thuộc, OT đêm ngày lễ, làm tròn | 3 ngày |
| 3 | Parking: OT request + duyệt + trần 40/200 giờ; lịch lễ; tách phút theo loại; gRPC `GetLockedPeriodWork`; nghỉ phép (đơn, số dư) | 4 ngày |
| 4 | Kỳ lương: tạo, tính, điều chỉnh, duyệt, chốt, đã trả; audit; khấu trừ ≤ 30% | 3 ngày |
| 5 | FE: tab Lương (Manager), cấu hình và duyệt (Admin), Phiếu lương (Staff), đơn OT/nghỉ | 4 ngày |
| 6 | Xuất file (bảng lương, chuyển khoản, BH, thuế), thông báo, tổng hợp năm, tài liệu API | 2 ngày |
| | **Tổng** | **khoảng 19 ngày công** (bỏ GĐ 3 phần nghỉ phép và GĐ 6 thì khoảng 15 ngày) |

**Bản nhỏ nhất để demo (khoảng 8–9 ngày):**
- GĐ 1 + GĐ 2;
- OT đơn giản (Manager đánh dấu OT trên bản ghi công);
- lịch lễ;
- kỳ lương Draft → Finalized;
- phiếu lương cho Staff;
- chưa có nghỉ phép và xuất file BH/thuế.

## 11. Rủi ro và câu hỏi cần chốt
1. **Ngày công chuẩn:** theo lịch tháng hay cố định 26 ngày?
2. **OT:** ca hiện tại cố định. Tính OT khi ở lại quá giờ ca (cần đơn duyệt), hay chỉ khi được xếp ca vào ngày nghỉ/lễ?
3. **Ngày nghỉ hằng tuần** của nhân viên ca xoay: cố định Chủ nhật, hay theo lịch xếp?
4. **Lao động thử việc và thời vụ** có trong phạm vi demo không?
5. **Vùng lương của 3 bãi** (A Nguyễn Huệ, B ngoài trời, C ngầm). Cần địa chỉ hành chính chính xác.
6. Chỉ **xuất file chi trả** (demo) hay chi lương qua ví/Payment? Đề xuất chỉ xuất file, vì chi lương qua ví làm phát sinh nghĩa vụ trung gian thanh toán.
7. Ai đóng vai **kế toán/HR**: Admin hiện có, hay thêm vai trò mới?
8. Các chỗ ⚠ cần đối chiếu văn bản gốc: trần BHTN, kinh phí công đoàn, khoản không tính đóng BH, mức miễn ăn ca/đồng phục, ngưỡng khấu trừ 10%, cách làm tròn thuế, lịch nghỉ lễ 2026–2027.
9. **Phụ thuộc:**
   - phần OT, lịch lễ, phép nằm ở Parking (nhánh shift của Lộc);
   - thưởng doanh thu cho Manager cần lỗi L13 (doanh thu dashboard) được sửa.

## 12. Nguồn
- Bộ luật Lao động 2019 (45/2019/QH14); Nghị định 145/2020/NĐ-CP
- Nghị định 293/2025/NĐ-CP (lương tối thiểu vùng từ 01/01/2026): [Báo Pháp luật](https://baophapluat.vn/chinh-phu-quyet-dinh-tang-luong-toi-thieu-vung-tu-1-1-2026.html), [Thư viện pháp luật](https://thuvienphapluat.vn/lao-dong-tien-luong/muc-luong-toi-thieu-vung-2026-la-bao-nhieu-54177.html)
- Nghị định 161/2026/NĐ-CP (lương cơ sở 2.530.000 từ 01/7/2026): [LuatVietnam](https://luatvietnam.vn/lao-dong/nghi-dinh-161-2026-nd-cp-quy-dinh-muc-luong-co-so-va-che-do-tien-thuong-cho-can-bo-cong-chuc-434784-d1.html), [Tạp chí Công Thương](https://tapchicongthuong.vn/chinh-thuc-tang-luong-co-so-len-2-530-000-dong-thang-tu-01-7-2026-518417.htm)
- Luật BHXH 2024 (41/2024/QH15); tỷ lệ và trần đóng: [MISA AMIS](https://amis.misa.vn/292831/ty-le-dong-bhxh/), [Thư viện pháp luật](https://thuvienphapluat.vn/lao-dong-tien-luong/muc-luong-dong-bhxh-toi-da-2026-la-bao-nhieu-56330.html), [LuatVietnam](https://luatvietnam.vn/bao-hiem/muc-dong-bao-hiem-xa-hoi-563-21732-article.html)
- Luật Việc làm 2025 (74/2025/QH15), Nghị định 374/2025/NĐ-CP: [LuatVietnam](https://luatvietnam.vn/lao-dong-tien-luong/diem-moi-cua-luat-viec-lam-2025-562-102940-article.html), [EY](https://www.ey.com/vi_vn/technical/tax/tax-and-law-updates/tin-nhanh-phap-ly-thang-7-nam-2025-luat-viec-lam-2025-va-ngh-dinh-158-2025-nd-cp)
- Luật Thuế TNCN 109/2025/QH15 (biểu 5 bậc, Điều 9): [Văn bản trên vbpl.vn](https://vbpl.vn/en/van-ban/chi-tiet/luat-thue-thu-nhap-ca-nhan-so-109-2025-qh15--187045), [Chính phủ: chi tiết biểu thuế](https://xaydungchinhsach.chinhphu.vn/chi-tiet-bieu-thue-thu-nhap-ca-nhan-luy-tien-tung-phan-119260327091407544.htm), [Forvis Mazars](https://www.forvismazars.com/vn/vi/n-ph-m-s-ki-n/c-p-nh-t-v-vi-t-nam/b-n-tin-thong-bao-chuyen-mon/b-n-tin-v-thu-va-phap-ly/lu-t-thu-tncn-m-i-s-109-2025-qh15)
- Nghị quyết 110/2025/UBTVQH15 (giảm trừ gia cảnh 15,5 / 6,2 triệu): [Thư viện pháp luật](https://thuvienphapluat.vn/ma-so-thue/phap-luat-thue/cong-thuc-tinh-thue-tncn-theo-bieu-thue-luy-tien-5-bac-moi-nhat-2026-80072-216563.html), [LSVN](https://lsvn.vn/nhung-quy-dinh-moi-ve-thue-tncn-doi-voi-nguoi-lam-cong-tien-luong-a178825.html)
- Luật Bảo vệ dữ liệu cá nhân 2025 (91/2025/QH15); Luật Kế toán 2015
