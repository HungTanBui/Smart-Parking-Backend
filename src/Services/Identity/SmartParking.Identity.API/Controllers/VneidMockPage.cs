using System.Net;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// HTML of the fake VNeID login page. Layout follows sso.dancuquocgia.gov.vn (password + 6-digit code, or QR),
/// but it carries no state emblem or ministry branding and says clearly that it is not the real VNeID.
/// </summary>
internal static class VneidMockPage
{
    public static string Error(string message) =>
        Shell($"""
            <div class="card narrow">
              <h1>Không thể đăng nhập</h1>
              <p class="error">{WebUtility.HtmlEncode(message)}</p>
              <p>Vui lòng quay lại SPACEIN và thử lại.</p>
            </div>
            """, "");

    public static string Render(string sessionId, string citizensJson) =>
        Shell(Body, Script.Replace("__SESSION__", sessionId).Replace("__CITIZENS__", citizensJson));

    private static string Shell(string body, string script) => $$"""
        <!doctype html>
        <html lang="vi">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>VNeID (giả lập) – Đăng nhập</title>
        <style>
          * { box-sizing: border-box; }
          body { margin: 0; font-family: "Segoe UI", Roboto, Arial, sans-serif; color: #1f2937;
                 background: radial-gradient(circle at 50% 30%, #a3121b 0%, #7a0c12 55%, #5c070c 100%); min-height: 100vh; }
          .banner { background: #fde68a; color: #7c2d12; text-align: center; padding: 8px 16px; font-size: 14px; font-weight: 600; }
          header { text-align: center; color: #fde68a; padding: 28px 16px 8px; }
          .logo { width: 84px; height: 84px; margin: 0 auto 8px; border-radius: 50%; background: #f5c242;
                  display: grid; place-items: center; color: #8b0f16; font-weight: 800; font-size: 18px; box-shadow: 0 0 0 6px rgba(253,230,138,.25); }
          header h2 { margin: 4px 0 0; font-size: 20px; letter-spacing: .5px; }
          header p { margin: 4px 0 0; font-size: 14px; color: #fcd34d; }
          main { display: flex; flex-wrap: wrap; gap: 24px; justify-content: center; align-items: flex-start; padding: 24px 16px 48px; }
          .card { background: #fff; border-radius: 12px; display: flex; flex-wrap: wrap; max-width: 760px; width: 100%; overflow: hidden; }
          .card.narrow { display: block; max-width: 460px; padding: 28px; margin: 40px auto; }
          .form { flex: 1 1 320px; padding: 28px; }
          .qr { flex: 0 1 280px; padding: 28px; border-left: 1px solid #e5e7eb; text-align: center; }
          h1 { font-size: 22px; font-weight: 600; margin: 0 0 20px; }
          label { display: block; font-size: 13px; color: #6b7280; margin-bottom: 4px; }
          input, select { width: 100%; padding: 12px 14px; border: 1px solid #d1d5db; border-radius: 8px; font-size: 15px; margin-bottom: 14px; }
          input:focus, select:focus { outline: 2px solid #dc2626; border-color: transparent; }
          button { cursor: pointer; border: 0; border-radius: 8px; padding: 12px 16px; font-size: 15px; font-weight: 600; }
          .primary { width: 100%; background: #d71920; color: #fff; }
          .primary:disabled { background: #e5e7eb; color: #9ca3af; cursor: default; }
          .secondary { background: #f3f4f6; color: #374151; }
          .error { color: #dc2626; font-size: 14px; min-height: 20px; margin: 0 0 10px; }
          canvas { width: 180px; height: 180px; image-rendering: pixelated; }
          .hint { font-size: 13px; color: #6b7280; }
          .side { width: 300px; max-width: 100%; display: flex; flex-direction: column; gap: 16px; }
          .phone { background: #111827; border-radius: 28px; padding: 14px; color: #fff; }
          .phone .screen { background: #fff; color: #1f2937; border-radius: 18px; min-height: 220px; padding: 16px; }
          .phone h3 { margin: 0 0 8px; font-size: 15px; text-align: center; }
          .code { font-size: 30px; letter-spacing: 6px; color: #d71920; font-weight: 700; text-align: center; border: 1px solid #e5e7eb; border-radius: 10px; padding: 8px; margin: 10px 0; }
          .accounts { background: rgba(255,255,255,.95); border-radius: 12px; padding: 14px 16px; font-size: 13px; }
          .accounts table { width: 100%; border-collapse: collapse; }
          .accounts td { padding: 4px 2px; border-bottom: 1px solid #f3f4f6; }
          .accounts button { padding: 4px 8px; font-size: 12px; }
          .modal { position: fixed; inset: 0; background: rgba(0,0,0,.45); display: none; align-items: center; justify-content: center; padding: 16px; }
          .modal.open { display: flex; }
          .dialog { background: #fff; border-radius: 12px; max-width: 460px; width: 100%; padding: 28px; text-align: center; }
          .digits { display: flex; gap: 10px; justify-content: center; margin: 16px 0; }
          .digits input { width: 46px; height: 52px; text-align: center; font-size: 22px; margin: 0; padding: 0; }
          .options { display: flex; gap: 12px; margin: 12px 0 18px; }
          .options button { flex: 1; background: #fff; border: 1px solid #fcd34d; color: #374151; font-weight: 500; font-size: 14px; }
          .options button:disabled { color: #9ca3af; cursor: default; }
          .actions { display: flex; gap: 12px; }
          .actions button { flex: 1; }
          @media (max-width: 640px) { .qr { border-left: 0; border-top: 1px solid #e5e7eb; } }
        </style>
        </head>
        <body>
        <div class="banner">Môi trường thử nghiệm của SPACEIN – đây KHÔNG phải VNeID thật. Không nhập thông tin cá nhân thật.</div>
        <header>
          <div class="logo">VNeID</div>
          <h2>VNeID GIẢ LẬP</h2>
          <p>Dùng để thử luồng đăng nhập định danh điện tử</p>
        </header>
        {{body}}
        <script>{{script}}</script>
        </body>
        </html>
        """;

    private const string Body = """
        <main>
          <div class="card">
            <form class="form" id="loginForm" autocomplete="off">
              <h1>Đăng nhập VNeID</h1>
              <label for="idNumber">Số định danh cá nhân</label>
              <input id="idNumber" inputmode="numeric" maxlength="12" placeholder="Số định danh cá nhân">
              <label for="password">Mật khẩu</label>
              <input id="password" type="password" placeholder="Mật khẩu">
              <p class="error" id="loginError" role="alert"></p>
              <button class="primary" type="submit">Đăng nhập</button>
              <p class="hint" style="margin-top:16px"><a href="#" id="cancelLink">Huỷ và quay lại SPACEIN</a></p>
            </form>
            <div class="qr">
              <canvas id="qrCanvas" width="29" height="29" aria-label="Mã QR giả lập"></canvas>
              <p class="hint">Hoặc quét mã QR bằng ứng dụng VNeID để đăng nhập.</p>
              <label for="qrCitizen">Mô phỏng: quét bằng app của</label>
              <select id="qrCitizen"></select>
              <button class="secondary" id="qrScan" type="button" style="width:100%">Mô phỏng đã quét bằng app</button>
              <p class="error" id="qrError" role="alert"></p>
            </div>
          </div>
          <aside class="side">
            <div class="phone" aria-live="polite">
              <div class="screen" id="phoneScreen">
                <h3>Ứng dụng VNeID (giả lập)</h3>
                <p class="hint" style="text-align:center">Chưa có yêu cầu đăng nhập.</p>
              </div>
            </div>
            <div class="accounts">
              <strong>Công dân thử</strong> (mật khẩu đều là <code>Vneid@123</code>)
              <table id="accounts"></table>
            </div>
          </aside>
        </main>
        <div class="modal" id="otpModal" role="dialog" aria-modal="true" aria-labelledby="otpTitle">
          <div class="dialog">
            <h1 id="otpTitle" style="font-size:18px;margin-bottom:8px">Nhập mã xác nhận đăng nhập</h1>
            <p class="hint" id="otpHint">Mã xác nhận đã được gửi về ứng dụng VNeID. Mở ứng dụng VNeID để lấy mã xác nhận và nhập mã tại đây:</p>
            <div class="digits" id="digits"></div>
            <p class="error" id="otpError" role="alert"></p>
            <div class="options">
              <button type="button" id="resendBtn" disabled>Gửi lại mã<br><small id="resendTimer"></small></button>
              <button type="button" id="smsBtn">SMS<br><small>Gửi mã xác nhận về số điện thoại</small></button>
            </div>
            <div class="actions">
              <button class="secondary" type="button" id="otpCancel">Huỷ bỏ</button>
              <button class="primary" type="button" id="otpConfirm" disabled>Xác nhận</button>
            </div>
          </div>
        </div>
        """;

    private const string Script = """
        const SESSION = "__SESSION__";
        const CITIZENS = __CITIZENS__;
        const $ = (id) => document.getElementById(id);
        let timer = null;

        async function call(path, body) {
          const res = await fetch("./" + path, { method: "POST", headers: { "Content-Type": "application/json" },
            body: JSON.stringify(Object.assign({ sessionId: SESSION }, body)) });
          const data = await res.json().catch(() => ({}));
          if (!res.ok) throw new Error(data.message || "Có lỗi xảy ra, vui lòng thử lại.");
          return data;
        }

        CITIZENS.forEach((c, i) => {
          $("accounts").insertAdjacentHTML("beforeend",
            `<tr><td>${c.fullName}${c.hasEmail ? "" : " <small>(không có email)</small>"}<br><code>${c.idNumber}</code></td>` +
            `<td><button type="button" class="secondary" data-i="${i}">Điền</button></td></tr>`);
          $("qrCitizen").insertAdjacentHTML("beforeend", `<option value="${i}">${c.fullName}</option>`);
        });
        $("accounts").addEventListener("click", (e) => {
          const i = e.target.dataset.i;
          if (i === undefined) return;
          $("idNumber").value = CITIZENS[i].idNumber;
          $("password").value = CITIZENS[i].password;
        });

        // Decorative QR-like pattern derived from the session id (not a scannable code)
        (function drawQr() {
          const ctx = $("qrCanvas").getContext("2d");
          ctx.fillStyle = "#fff"; ctx.fillRect(0, 0, 29, 29); ctx.fillStyle = "#000";
          let seed = [...SESSION].reduce((a, ch) => (a * 31 + ch.charCodeAt(0)) >>> 0, 7);
          const rnd = () => ((seed = (seed * 1103515245 + 12345) >>> 0) >>> 16) & 1;
          for (let y = 1; y < 28; y++) for (let x = 1; x < 28; x++) if (rnd()) ctx.fillRect(x, y, 1, 1);
          [[1, 1], [21, 1], [1, 21]].forEach(([x, y]) => {
            ctx.fillStyle = "#000"; ctx.fillRect(x, y, 7, 7);
            ctx.fillStyle = "#fff"; ctx.fillRect(x + 1, y + 1, 5, 5);
            ctx.fillStyle = "#000"; ctx.fillRect(x + 2, y + 2, 3, 3);
          });
        })();

        for (let i = 0; i < 6; i++) $("digits").insertAdjacentHTML("beforeend",
          `<input inputmode="numeric" maxlength="1" aria-label="Số thứ ${i + 1}">`);
        const digitInputs = [...$("digits").querySelectorAll("input")];
        const otpValue = () => digitInputs.map((d) => d.value).join("");
        digitInputs.forEach((input, i) => {
          input.addEventListener("input", () => {
            input.value = input.value.replace(/\D/g, "").slice(-1);
            if (input.value && i < 5) digitInputs[i + 1].focus();
            $("otpConfirm").disabled = otpValue().length !== 6;
          });
          input.addEventListener("keydown", (e) => { if (e.key === "Backspace" && !input.value && i > 0) digitInputs[i - 1].focus(); });
          input.addEventListener("paste", (e) => {
            const text = (e.clipboardData.getData("text") || "").replace(/\D/g, "").slice(0, 6);
            if (text.length < 2) return;
            e.preventDefault();
            digitInputs.forEach((d, j) => { d.value = text[j] || ""; });
            $("otpConfirm").disabled = otpValue().length !== 6;
          });
        });

        function showCode(sent) {
          const name = CITIZENS.find((c) => c.idNumber === $("idNumber").value.trim())?.fullName || "";
          $("phoneScreen").innerHTML = sent.channel === "sms"
            ? `<h3>Tin nhắn SMS (giả lập)</h3><p>VNeID: Ma xac nhan dang nhap SPACEIN cua ban la</p><div class="code">${sent.otp}</div><p class="hint">Mã có hiệu lực 3 phút.</p>`
            : `<h3>Xác nhận đăng nhập</h3><p>${name ? name + ", bạn" : "Bạn"} đang yêu cầu đăng nhập trên <b style="color:#d71920">SPACEIN</b>. Nhập mã xác nhận dưới đây để tiến hành đăng nhập</p><div class="code">${sent.otp}</div><p class="hint">Nếu không phải bạn, hãy bỏ qua mã này và đổi mật khẩu.</p>`;
          $("otpHint").textContent = sent.channel === "sms"
            ? "Mã xác nhận đã được gửi về số điện thoại của bạn. Nhập mã tại đây:"
            : "Mã xác nhận đã được gửi về ứng dụng VNeID. Mở ứng dụng VNeID để lấy mã xác nhận và nhập mã tại đây:";
          startCountdown(sent.resendAfterSeconds);
        }

        function startCountdown(seconds) {
          clearInterval(timer);
          const end = Date.now() + seconds * 1000;
          const tick = () => {
            const left = Math.max(0, Math.round((end - Date.now()) / 1000));
            $("resendBtn").disabled = left > 0;
            $("resendTimer").textContent = left > 0
              ? `Gửi lại sau: ${String(Math.floor(left / 60)).padStart(2, "0")}:${String(left % 60).padStart(2, "0")}`
              : "Nhận mã xác nhận mới";
            if (!left) clearInterval(timer);
          };
          tick(); timer = setInterval(tick, 1000);
        }

        function openOtp(sent) {
          digitInputs.forEach((d) => { d.value = ""; });
          $("otpConfirm").disabled = true; $("otpError").textContent = "";
          $("otpModal").classList.add("open");
          showCode(sent);
          digitInputs[0].focus();
        }

        async function cancel() {
          try { location.href = (await call("cancel", {})).redirectUrl; }
          catch (err) { $("loginError").textContent = err.message; }
        }

        $("loginForm").addEventListener("submit", async (e) => {
          e.preventDefault();
          $("loginError").textContent = "";
          const idNumber = $("idNumber").value.trim(), password = $("password").value;
          if (!idNumber) { $("loginError").textContent = "Số định danh cá nhân không được bỏ trống"; return; }
          if (!password) { $("loginError").textContent = "Mật khẩu không được bỏ trống"; return; }
          try { openOtp(await call("password", { idNumber, password })); }
          catch (err) { $("loginError").textContent = err.message; }
        });
        $("resendBtn").addEventListener("click", async () => {
          try { showCode(await call("resend", { viaSms: false })); $("otpError").textContent = ""; }
          catch (err) { $("otpError").textContent = err.message; }
        });
        $("smsBtn").addEventListener("click", async () => {
          try { showCode(await call("resend", { viaSms: true })); $("otpError").textContent = ""; }
          catch (err) { $("otpError").textContent = err.message; }
        });
        $("otpConfirm").addEventListener("click", async () => {
          try { location.href = (await call("verify", { otp: otpValue() })).redirectUrl; }
          catch (err) { $("otpError").textContent = err.message; }
        });
        $("otpCancel").addEventListener("click", () => { $("otpModal").classList.remove("open"); clearInterval(timer); });
        $("cancelLink").addEventListener("click", (e) => { e.preventDefault(); cancel(); });
        $("qrScan").addEventListener("click", async () => {
          try { location.href = (await call("qr", { citizenIndex: Number($("qrCitizen").value) })).redirectUrl; }
          catch (err) { $("qrError").textContent = err.message; }
        });
        """;
}
