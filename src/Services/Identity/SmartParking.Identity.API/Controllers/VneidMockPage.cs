using System.Net;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// HTML of the fake VNeID login page. Layout follows sso.dancuquocgia.gov.vn (password + 6-digit code, or QR,
/// help text, intro band, footer), with a redrawn logo marked "GIẢ LẬP" and no ministry name, so it cannot
/// pass for the real VNeID.
/// </summary>
internal static class VneidMockPage
{
    // QR artwork supplied by the team (decorative, 1 px per module, scaled up with pixelated rendering)
    private const string QrDataUri =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAACkAAAApAQAAAACAGz1bAAABCUlEQVR42n3QTyhDcQAH8O/v+/vxXr3JTtpS9oqSfznJyGqKgyQ3yoEcHZSjw1Iu4rabR61cZBflQMlJuaA0lJpo6R1wmLyhvW32M3cHp8/9I2oAsEoAAP5QaP5cNEHj5CzsgTpxFbShEOibJQjRFgIoE73mE1geGo8EwcbXlq4SWE5Nnl6DNct9Owdlfi+ahJIvt5t3FxQPB/dL4Ff2sS4NWluXMQ+s9mekDeqJkY04VGV73jWh5MDHqAa51jpng0Y+drQDFverw2mwYcbRSajKrv9s3chl4/vdCdOa9ts9sNBRn4tD+LlQJxao192xKIhSqskB8XM4mAXlSrH7GMLrQWBKiH8KfgG6n1VOecZtUgAAAABJRU5ErkJggg==";

    // Original artwork in the style of the VNeID mark (faceted gold star, red shield), with a "GIẢ LẬP" ribbon
    private const string LogoSvg = """
        <svg class="logo" viewBox="0 0 120 132" role="img" aria-label="Logo VNeID giả lập">
          <defs>
            <linearGradient id="gl" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#fff3b0"/><stop offset="1" stop-color="#f7c948"/></linearGradient>
            <linearGradient id="gd" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#f2b21c"/><stop offset="1" stop-color="#c98a0b"/></linearGradient>
            <linearGradient id="sh" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#e3262e"/><stop offset="1" stop-color="#a50f16"/></linearGradient>
            <linearGradient id="rb" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2b2b2b"/><stop offset="1" stop-color="#111"/></linearGradient>
          </defs>
          <polygon points="60.0,4.0 73.5,41.4 113.3,42.7 81.9,67.1 92.9,105.3 60.0,83.0 27.1,105.3 38.1,67.1 6.7,42.7 46.5,41.4"
                   fill="#c98a0b" stroke="#9a6806" stroke-width="3" stroke-linejoin="round"/>
          <polygon points="60,60 46.5,41.4 60.0,4.0" fill="url(#gl)"/>
          <polygon points="60,60 60.0,4.0 73.5,41.4" fill="url(#gd)"/>
          <polygon points="60,60 73.5,41.4 113.3,42.7" fill="url(#gl)"/>
          <polygon points="60,60 113.3,42.7 81.9,67.1" fill="url(#gd)"/>
          <polygon points="60,60 81.9,67.1 92.9,105.3" fill="url(#gl)"/>
          <polygon points="60,60 92.9,105.3 60.0,83.0" fill="url(#gd)"/>
          <polygon points="60,60 60.0,83.0 27.1,105.3" fill="url(#gl)"/>
          <polygon points="60,60 27.1,105.3 38.1,67.1" fill="url(#gd)"/>
          <polygon points="60,60 38.1,67.1 6.7,42.7" fill="url(#gl)"/>
          <polygon points="60,60 6.7,42.7 46.5,41.4" fill="url(#gd)"/>
          <path d="M60 30 L82 37 V57 C82 71 73 80 60 86 C47 80 38 71 38 57 V37 Z" fill="#f7c948"/>
          <path d="M60 33 L79 39 V57 C79 69 71.5 77 60 82.5 C48.5 77 41 69 41 57 V39 Z" fill="url(#sh)"/>
          <text x="60" y="50" text-anchor="middle" font-family="Arial, Helvetica, sans-serif" font-size="10.5" font-weight="900" fill="#fff" letter-spacing=".3">VNeID</text>
          <circle cx="60" cy="64" r="9.5" fill="none" stroke="#f7c948" stroke-width="1.6"/>
          <polygon points="60,57.5 61.6,62.3 66.6,62.3 62.5,65.2 64.1,70 60,67.1 55.9,70 57.5,65.2 53.4,62.3 58.4,62.3" fill="#f7c948"/>
          <path d="M47 63 q2 9 9 13 M73 63 q-2 9 -9 13" fill="none" stroke="#f7c948" stroke-width="1.3" stroke-linecap="round"/>
          <path d="M14 106 h92 l-6 9 6 9 h-92 l6 -9 z" fill="url(#rb)" stroke="#f7c948" stroke-width="1.5"/>
          <text x="60" y="119.5" text-anchor="middle" font-family="Arial, Helvetica, sans-serif" font-size="11" font-weight="900"
                fill="#fde047" letter-spacing="2.5">GIẢ LẬP</text>
        </svg>
        """;

    /// <summary>
    /// Renders the provider error page shown instead of redirecting to an unverified redirect_uri.
    /// </summary>
    /// <param name="message">Error message; HTML-encoded before rendering.</param>
    /// <returns>The complete HTML page.</returns>
    public static string Error(string message) =>
        Shell($"""
            <main class="hero"><div class="card narrow">
              <h1>Không thể đăng nhập</h1>
              <p class="error">{WebUtility.HtmlEncode(message)}</p>
              <p>Vui lòng quay lại SPACEIN và thử lại.</p>
            </div></main>
            """, "");

    /// <summary>
    /// Renders the fake VNeID login page for one login session.
    /// </summary>
    /// <param name="sessionId">Mock login session ID used by the page script.</param>
    /// <param name="citizensJson">JSON list of test citizens shown on the page.</param>
    /// <returns>The complete HTML page.</returns>
    public static string Render(string sessionId, string citizensJson) =>
        Shell(Body.Replace("__QR__", QrDataUri).Replace("__LOGO__", LogoSvg), Script.Replace("__SESSION__", sessionId).Replace("__CITIZENS__", citizensJson));

    /// <summary>
    /// Wraps a page body and script in the shared HTML document (head, styles, header and footer).
    /// </summary>
    /// <param name="body">HTML of the main content.</param>
    /// <param name="script">JavaScript placed at the end of the page.</param>
    /// <returns>The complete HTML document.</returns>
    private static string Shell(string body, string script) => $$"""
        <!doctype html>
        <html lang="vi">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>VNeID (giả lập) – Đăng nhập</title>
        <style>
          * { box-sizing: border-box; }
          body { margin: 0; font-family: "Segoe UI", Roboto, Arial, sans-serif; color: #1f2937; background: #fff; }
          a { color: inherit; }
          .banner { background: #fde68a; color: #7c2d12; text-align: center; padding: 8px 16px; font-size: 13px; font-weight: 600; }
          .hero { background-color: #8b0b12;
                  background-image: radial-gradient(circle at 50% 20%, rgba(255,255,255,.08), transparent 55%),
                    repeating-radial-gradient(circle at 50% 30%, rgba(255,214,102,.05) 0 2px, transparent 2px 28px);
                  padding: 28px 16px 56px; }
          .brand { text-align: center; color: #fde68a; }
          .logo { width: 120px; height: 132px; display: block; margin: 0 auto 6px; filter: drop-shadow(0 4px 10px rgba(0,0,0,.35)); }
          .brand h2 { margin: 6px 0 0; font-size: 22px; font-weight: 800; letter-spacing: .5px; color: #fcd34d; }
          .brand p { margin: 2px 0 0; font-size: 15px; color: #fde68a; }
          .layout { display: flex; flex-wrap: wrap; gap: 24px; justify-content: center; align-items: flex-start; margin-top: 28px; }
          .card { background: #fff; border-radius: 12px; display: flex; flex-wrap: wrap; max-width: 760px; width: 100%; overflow: hidden; box-shadow: 0 20px 40px rgba(0,0,0,.25); }
          .card.narrow { display: block; max-width: 460px; padding: 28px; margin: 40px auto; }
          .form { flex: 1 1 340px; padding: 32px 30px 28px; }
          .qr { flex: 0 1 290px; padding: 32px 28px; border-left: 1px solid #e5e7eb; text-align: center; }
          h1 { font-size: 22px; font-weight: 600; margin: 0 0 22px; color: #374151; }
          .field { position: relative; margin-bottom: 6px; }
          .field svg { position: absolute; left: 14px; top: 50%; transform: translateY(-50%); width: 18px; height: 18px; color: #6b7280; }
          .field input { width: 100%; padding: 13px 44px; border: 1px solid #d1d5db; border-radius: 8px; font-size: 15px; }
          .field input:focus { outline: none; border-color: #d71920; box-shadow: 0 0 0 3px rgba(215,25,32,.15); }
          .field.invalid input { border-color: #dc2626; }
          .eye { position: absolute; right: 8px; top: 50%; transform: translateY(-50%); background: none; border: 0; padding: 6px; cursor: pointer; color: #4b5563; }
          .eye svg { position: static; transform: none; }
          .field-error { color: #dc2626; font-size: 13px; min-height: 18px; margin: 2px 0 10px; }
          button { cursor: pointer; border: 0; border-radius: 8px; padding: 12px 16px; font-size: 15px; font-weight: 600; font-family: inherit; }
          .primary { width: 100%; background: #d71920; color: #fff; }
          .primary:hover { background: #b5141a; }
          .primary:disabled { background: #e5e7eb; color: #9ca3af; cursor: default; }
          .secondary { background: #f3f4f6; color: #374151; }
          .back { width: 100%; margin-top: 12px; display: flex; align-items: center; justify-content: center; gap: 8px;
                  background: #fff; color: #b5141a; border: 1.5px solid #f3c4c6; border-radius: 999px; padding: 10px 16px; font-size: 14px; }
          .back:hover { background: #fff5f5; border-color: #d71920; }
          .back svg { width: 16px; height: 16px; transition: transform .15s; }
          .back:hover svg { transform: translateX(-3px); }
          .error { color: #dc2626; font-size: 14px; min-height: 20px; margin: 0 0 10px; }
          .help { font-size: 13px; color: #374151; margin-top: 16px; }
          .help button { background: none; padding: 0; font-size: 13px; font-weight: 700; font-style: italic; text-decoration: underline; color: #111827; }
          .help ol { margin: 8px 0 0; padding-left: 18px; line-height: 1.6; color: #374151; }
          .qr img { width: 190px; height: 190px; image-rendering: pixelated; display: block; margin: 0 auto 14px; }
          .qr p.big { font-weight: 600; color: #374151; margin: 0 0 18px; line-height: 1.5; }
          .hint { font-size: 13px; color: #6b7280; }
          .sim { border-top: 1px dashed #e5e7eb; padding-top: 14px; text-align: left; }
          .sim label { display: block; font-size: 12px; color: #6b7280; margin-bottom: 4px; }
          .sim select { width: 100%; padding: 9px 10px; border: 1px solid #d1d5db; border-radius: 8px; margin-bottom: 8px; font-size: 14px; }
          .sim button { width: 100%; font-size: 14px; padding: 10px; }
          .side { width: 300px; max-width: 100%; display: flex; flex-direction: column; gap: 16px; }
          .phone { background: #111827; border-radius: 28px; padding: 14px; color: #fff; box-shadow: 0 20px 40px rgba(0,0,0,.25); }
          .phone .screen { background: #fff; color: #1f2937; border-radius: 18px; min-height: 220px; padding: 16px; }
          .phone h3 { margin: 0 0 8px; font-size: 15px; text-align: center; }
          .code { font-size: 30px; letter-spacing: 6px; color: #d71920; font-weight: 700; text-align: center; border: 1px solid #e5e7eb; border-radius: 10px; padding: 8px; margin: 10px 0; }
          .accounts { background: rgba(255,255,255,.97); border-radius: 12px; padding: 14px 16px; font-size: 13px; }
          .accounts .list { max-height: 270px; overflow-y: auto; margin-top: 8px; }
          .accounts table { width: 100%; border-collapse: collapse; }
          .accounts td { padding: 5px 2px; border-bottom: 1px solid #f3f4f6; }
          .accounts small { color: #6b7280; }
          .accounts button { padding: 4px 10px; font-size: 12px; }
          .intro { max-width: 1100px; margin: 0 auto; padding: 56px 16px; display: flex; flex-wrap: wrap; gap: 40px; align-items: center; justify-content: center; }
          .mock-phone { width: 230px; height: 440px; border-radius: 36px; background: #111827; padding: 12px; box-shadow: 0 20px 40px rgba(0,0,0,.2); }
          .mock-phone .scr { height: 100%; border-radius: 26px; overflow: hidden; background: #f3f4f6; }
          .mock-phone .top { background: linear-gradient(#a3121b, #7a0c12); color: #fff; text-align: center; padding: 26px 12px 18px; }
          .mock-phone .pill { display: inline-block; background: rgba(255,255,255,.9); color: #374151; font-size: 11px; font-weight: 700; border-radius: 999px; padding: 3px 10px; }
          .mock-phone .avatar { width: 54px; height: 54px; border-radius: 50%; margin: 10px auto 6px; background: #fcd34d; color: #7a0c12; display: grid; place-items: center; font-weight: 800; }
          .mock-phone .name { font-weight: 800; letter-spacing: .5px; }
          .mock-phone .tiles { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; padding: 12px; }
          .mock-phone .tiles div { background: #fff; border-radius: 10px; height: 54px; font-size: 10px; color: #6b7280; display: grid; place-items: center; text-align: center; padding: 4px; }
          .intro-text { max-width: 520px; }
          .intro-text h3 { font-size: 30px; margin: 0 0 14px; color: #111827; }
          .intro-text p { color: #4b5563; line-height: 1.7; margin: 0 0 14px; }
          .intro-text ul { padding-left: 20px; color: #374151; line-height: 1.9; margin: 0; }
          footer { background: #6b0a10; color: #fde68a; padding: 28px 16px; }
          footer .inner { max-width: 1100px; margin: 0 auto; display: flex; flex-wrap: wrap; gap: 24px; align-items: center; justify-content: space-between; }
          footer .who { display: flex; gap: 14px; align-items: center; }
          footer .who .logo { width: 52px; height: 58px; margin: 0; }
          footer strong { color: #fcd34d; }
          footer p { margin: 3px 0; font-size: 13px; color: #fde68a; }
          footer .note { width: 100%; border-top: 1px solid rgba(253,230,138,.25); padding-top: 12px; font-size: 12px; text-align: center; color: #fcd9a0; }
          .modal { position: fixed; inset: 0; background: rgba(0,0,0,.45); display: none; align-items: center; justify-content: center; padding: 16px; z-index: 10; }
          .modal.open { display: flex; }
          .dialog { background: #fff; border-radius: 12px; max-width: 460px; width: 100%; padding: 28px; text-align: center; position: relative; }
          .dialog .x { position: absolute; top: 10px; right: 12px; background: none; font-size: 20px; color: #6b7280; padding: 4px 8px; }
          .shield { width: 46px; height: 46px; margin: 0 auto 8px; color: #d71920; }
          .digits { display: flex; gap: 10px; justify-content: center; margin: 16px 0; }
          .digits input { width: 46px; height: 52px; text-align: center; font-size: 22px; border: 1px solid #d1d5db; border-radius: 8px; }
          .digits input:focus { outline: none; border-color: #f5c242; box-shadow: 0 0 0 2px #fde68a; }
          .options { display: flex; gap: 12px; margin: 12px 0 18px; }
          .options button { flex: 1; background: #fff; border: 1px solid #fcd34d; color: #374151; font-weight: 500; font-size: 14px; }
          .options button:disabled { color: #9ca3af; cursor: default; }
          .actions { display: flex; gap: 12px; }
          .actions button { flex: 1; }
          @media (max-width: 640px) { .qr { border-left: 0; border-top: 1px solid #e5e7eb; } .intro-text h3 { font-size: 24px; } }
        </style>
        </head>
        <body>
        <div class="banner">Môi trường thử nghiệm của SPACEIN – đây KHÔNG phải VNeID thật. Không nhập thông tin cá nhân thật.</div>
        {{body}}
        <footer>
          <div class="inner">
            <div class="who">
              {{LogoSvg}}
              <div>
                <p><strong>VNeID GIẢ LẬP – Phòng thử nghiệm định danh điện tử SPACEIN</strong></p>
                <p>Đơn vị vận hành (giả lập): Nhóm phát triển SPACEIN – Smart Parking System</p>
              </div>
            </div>
            <div>
              <p>Địa chỉ (giả lập): Phòng Lab 01, Toà nhà SPACEIN Demo, TP. Hồ Chí Minh</p>
              <p>Tổng đài hỗ trợ thử nghiệm: 1900 0000 (không có thật)</p>
              <p>Email: vneid-mock@spacein.local</p>
            </div>
            <div class="note">© 2026 SPACEIN. Trang giả lập phục vụ kiểm thử luồng đăng nhập, không kết nối hệ thống định danh của Nhà nước.</div>
          </div>
        </footer>
        <script>{{script}}</script>
        </body>
        </html>
        """;

    private const string Body = """
        <main class="hero">
          <div class="brand">
            __LOGO__
            <h2>SPACEIN – MÔI TRƯỜNG THỬ NGHIỆM</h2>
            <p>Trung tâm giả lập định danh điện tử</p>
          </div>
          <div class="layout">
            <div class="card">
              <form class="form" id="loginForm" autocomplete="off" novalidate>
                <h1>Đăng nhập VNeID</h1>
                <div class="field" id="idField">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="8" r="4"/><path d="M4 21c0-4 4-6 8-6s8 2 8 6"/></svg>
                  <input id="idNumber" inputmode="numeric" maxlength="12" placeholder="Số định danh cá nhân" aria-label="Số định danh cá nhân">
                </div>
                <p class="field-error" id="idError"></p>
                <div class="field" id="pwField">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/></svg>
                  <input id="password" type="password" placeholder="Mật khẩu" aria-label="Mật khẩu">
                  <button type="button" class="eye" id="togglePw" aria-label="Hiện mật khẩu">
                    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2"><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12z"/><circle cx="12" cy="12" r="3"/></svg>
                  </button>
                </div>
                <p class="field-error" id="pwError"></p>
                <p class="error" id="loginError" role="alert"></p>
                <button class="primary" type="submit">Đăng nhập</button>
                <button class="back" type="button" id="backBtn">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"><path d="M15 18l-6-6 6-6"/></svg>
                  Quay lại SPACEIN
                </button>
                <div class="help">
                  Trường hợp không đăng nhập được, vui lòng <button type="button" id="helpToggle" aria-expanded="false">xem hướng dẫn</button>
                  <div id="helpBox" hidden>
                    <p style="margin:8px 0 0">Trường hợp bạn gặp vấn đề khi đăng nhập, bạn có thể thực hiện các thao tác như sau:</p>
                    <ol>
                      <li>Mã OTP về chậm, bạn hãy chuyển sang phương thức đăng nhập bằng quét mã QR (sử dụng điện thoại đã đăng nhập thành công tài khoản định danh điện tử để quét mã QR).</li>
                      <li>Các vấn đề khác, bạn hãy thử thực hiện: xóa cache của trình duyệt; nhấn tổ hợp phím Ctrl + F5 để tải lại trang và thực hiện đăng nhập lại.</li>
                    </ol>
                  </div>
                </div>
              </form>
              <div class="qr">
                <img src="__QR__" alt="Mã QR đăng nhập (giả lập)">
                <p class="big">Hoặc quét mã QR bằng ứng dụng VNeID để đăng nhập.</p>
                <div class="sim">
                  <label for="qrCitizen">Mô phỏng: quét bằng app của</label>
                  <select id="qrCitizen"></select>
                  <button class="secondary" id="qrScan" type="button">Mô phỏng đã quét bằng app</button>
                  <p class="error" id="qrError" role="alert"></p>
                </div>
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
                <strong>Công dân thử</strong> <small>(mật khẩu đều là <code>Vneid@123</code>)</small>
                <div class="list"><table id="accounts"></table></div>
              </div>
            </aside>
          </div>
        </main>
        <section class="intro">
          <div class="mock-phone" aria-hidden="true">
            <div class="scr">
              <div class="top">
                <span class="pill">Định danh mức 2 ★</span>
                <div class="avatar">SP</div>
                <div class="name">CÔNG DÂN THỬ</div>
              </div>
              <div class="tiles">
                <div>Mã QR<br>Thẻ căn cước</div><div>Mã QR<br>Định danh điện tử</div>
                <div>Ví giấy tờ</div><div>Thủ tục hành chính</div>
                <div>Gửi xe SPACEIN</div><div>Thông báo</div>
              </div>
            </div>
          </div>
          <div class="intro-text">
            <h3>Đơn giản hóa mọi thủ tục hành chính</h3>
            <p>Phiên bản giả lập giúp đội SPACEIN thử trọn luồng đăng nhập bằng tài khoản định danh điện tử mà không cần kết nối hệ thống thật.</p>
            <ul>
              <li>Đăng nhập bằng số định danh và mật khẩu, xác nhận bằng mã 6 số.</li>
              <li>Hoặc quét mã QR bằng ứng dụng (mô phỏng).</li>
              <li>Thông tin họ tên, ngày sinh, số điện thoại được chia sẻ cho SPACEIN sau khi xác thực.</li>
            </ul>
          </div>
        </section>
        <div class="modal" id="otpModal" role="dialog" aria-modal="true" aria-labelledby="otpTitle">
          <div class="dialog">
            <button type="button" class="x" id="otpClose" aria-label="Đóng">×</button>
            <svg class="shield" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M12 2l8 3v6c0 5-3.5 9-8 11-4.5-2-8-6-8-11V5z"/><circle cx="12" cy="10" r="3"/><path d="M7 17c1-2 3-3 5-3s4 1 5 3"/></svg>
            <h1 id="otpTitle" style="font-size:18px;margin-bottom:8px">Nhập mã xác nhận đăng nhập</h1>
            <p class="hint" id="otpHint"></p>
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
            `<tr><td>${c.fullName}<br><small><code>${c.idNumber}</code> · ${c.gender}, ${c.birthYear}</small></td>` +
            `<td><button type="button" class="secondary" data-i="${i}">Điền</button></td></tr>`);
          $("qrCitizen").insertAdjacentHTML("beforeend", `<option value="${i}">${c.fullName}</option>`);
        });
        $("accounts").addEventListener("click", (e) => {
          const i = e.target.dataset.i;
          if (i === undefined) return;
          $("idNumber").value = CITIZENS[i].idNumber;
          $("password").value = CITIZENS[i].password;
          clearFieldErrors();
        });

        $("togglePw").addEventListener("click", () => {
          const pw = $("password");
          pw.type = pw.type === "password" ? "text" : "password";
          $("togglePw").setAttribute("aria-label", pw.type === "password" ? "Hiện mật khẩu" : "Ẩn mật khẩu");
        });
        $("helpToggle").addEventListener("click", () => {
          const box = $("helpBox");
          box.hidden = !box.hidden;
          $("helpToggle").setAttribute("aria-expanded", String(!box.hidden));
        });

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

        function clearFieldErrors() {
          ["idError", "pwError", "loginError"].forEach((id) => { $(id).textContent = ""; });
          $("idField").classList.remove("invalid"); $("pwField").classList.remove("invalid");
        }

        function showCode(sent) {
          const name = CITIZENS.find((c) => c.idNumber === $("idNumber").value.trim())?.fullName || "";
          $("phoneScreen").innerHTML = sent.channel === "sms"
            ? `<h3>Tin nhắn SMS (giả lập)</h3><p>VNeID: Ma xac nhan dang nhap SPACEIN cua ban la</p><div class="code">${sent.otp}</div><p class="hint">Mã có hiệu lực 3 phút.</p>`
            : `<h3>Xác nhận đăng nhập</h3><p>${name ? name + ", bạn" : "Bạn"} đang yêu cầu đăng nhập trên <b style="color:#d71920">SPACEIN</b>. Nhập mã xác nhận dưới đây để tiến hành đăng nhập</p><div class="code">${sent.otp}</div><p class="hint">Nếu không phải bạn, hãy bỏ qua mã này và đổi mật khẩu.</p>`;
          $("otpHint").textContent = sent.channel === "sms"
            ? "Mã xác nhận đã được gửi về số điện thoại của bạn. Nhập mã tại đây:"
            : "Mã xác nhận đã được gửi về ứng dụng VNeID. Tiến hành mở ứng dụng VNeID để lấy mã xác nhận và nhập mã tại đây:";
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
        function closeOtp() { $("otpModal").classList.remove("open"); clearInterval(timer); }

        async function cancel() {
          try { location.href = (await call("cancel", {})).redirectUrl; }
          catch (err) { $("loginError").textContent = err.message; }
        }

        $("loginForm").addEventListener("submit", async (e) => {
          e.preventDefault();
          clearFieldErrors();
          const idNumber = $("idNumber").value.trim(), password = $("password").value;
          let ok = true;
          if (!idNumber) { $("idError").textContent = "Số định danh cá nhân không được bỏ trống"; $("idField").classList.add("invalid"); ok = false; }
          if (!password) { $("pwError").textContent = "Mật khẩu không được bỏ trống"; $("pwField").classList.add("invalid"); ok = false; }
          if (!ok) return;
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
        $("otpCancel").addEventListener("click", closeOtp);
        $("otpClose").addEventListener("click", closeOtp);
        $("backBtn").addEventListener("click", cancel);
        $("qrScan").addEventListener("click", async () => {
          try { location.href = (await call("qr", { citizenIndex: Number($("qrCitizen").value) })).redirectUrl; }
          catch (err) { $("qrError").textContent = err.message; }
        });
        """;
}
