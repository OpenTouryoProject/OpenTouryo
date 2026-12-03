//**********************************************************************************
//* サンプル アプリ・コントローラ
//**********************************************************************************

// テスト用クラスなので、必要に応じて流用 or 削除して下さい。

//**********************************************************************************
//* クラス名        ：ExternalLoginStateCookie
//* クラス日本語名  ：外部ログインの途中の状態を、改ざんできない形で Cookie に入れる
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/02  玄人 幸道         新規（#738。net10.0 版と同じ考え方。MultiPurposeAuthSite#449 の IdFederationStateCookie と同じ考え方）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

using System.Web;
using System.Web.Security;

using Newtonsoft.Json;

namespace MVC_Sample.Controllers
{
    /// <summary>
    /// 外部ログイン（OIDC・SAML2）の途中の状態を、改ざんできない形で Cookie に入れる（#738）。
    /// </summary>
    /// <remarks>
    /// **以前は、セッションに入れていた。** IdP からの戻りは、IdP のサイトから始まる移動
    /// （OIDC の認可応答の GET・SAML2 の HTTP-POST Binding の POST）なので、
    /// **IdP が別のサイトにあると、セッションの Cookie が戻りで送られず、状態を読めなかった。**
    /// セッションの Cookie は `SameSite=Lax`（.NET Framework の既定。sessionState の cookieSameSite）で、
    /// **別のサイトからの POST（SAML2）では送られない**（`Strict` にすれば、GET（OIDC）でも送られない）。
    ///
    /// **状態だけを、`SameSite=None; Secure` の別の Cookie に移す**（セッションの Cookie の `SameSite` は変えない）。
    /// net10.0 版（Samples4NetCore の MVC_Sample）と同じ形で、包み方だけが違う。
    ///
    /// | | |
    /// |---|---|
    /// | 包み方 | `MachineKey.Protect`（認証 Cookie と同じ鍵。**用途を分ける**） |
    /// | 期限 | **中に書いた期限で判定する**（`Lifetime`）。Cookie の期限は目安でしかない |
    /// | 使い方 | 開始で 1 回書き、**戻りで 1 回だけ読み、消す** |
    /// | 開けないとき | **無いものとして扱う**（書き換え・壊れ・鍵の交換・期限切れ）。**呼び出し側は、状態が無ければ断る** |
    ///
    /// **同時に進められる外部ログインは 1 つ**（開始のたびに上書きする。セッションのときと同じ）。
    /// **複数台にするなら machineKey を揃える**（Web.config。認証 Cookie と同じ）。
    /// </remarks>
    public static class ExternalLoginStateCookie
    {
        /// <summary>Cookie の名前</summary>
        public const string CookieName = "exlogin_state";

        /// <summary>用途（包む鍵を分ける）</summary>
        private const string Purpose = "MVC_Sample.ExternalLoginState.v1";

        /// <summary>期限を入れる鍵（状態の鍵と重ならない名前）</summary>
        private const string ExpiresKey = "__exp";

        /// <summary>状態の寿命（IdP でサインインし、戻るまでの時間）</summary>
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(20);

        /// <summary>読み書きの設定（**日付に読み替えない**）</summary>
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings()
        {
            DateParseHandling = DateParseHandling.None
        };

        /// <summary>状態を包んで、Cookie に書く（IdP へ送る直前に 1 回）</summary>
        /// <param name="context">HttpContextBase</param>
        /// <param name="values">状態（鍵と値）</param>
        public static void Save(HttpContextBase context, IDictionary<string, string> values)
        {
            DateTimeOffset expires = DateTimeOffset.UtcNow.Add(Lifetime);

            Dictionary<string, string> payload = new Dictionary<string, string>(values);
            payload[ExpiresKey] = expires.ToUnixTimeSeconds().ToString();

            byte[] protectedBytes = MachineKey.Protect(
                Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload, Settings)), Purpose);

            context.Response.Cookies.Add(ExternalLoginStateCookie.CreateCookie(
                HttpServerUtility.UrlTokenEncode(protectedBytes), expires.UtcDateTime));
        }

        /// <summary>戻りで、状態を読み、Cookie を消す（1 回だけ使う）</summary>
        /// <param name="context">HttpContextBase</param>
        /// <returns>状態（**Cookie が無い・開けない・期限切れなら空**。null にはしない）</returns>
        public static Dictionary<string, string> Load(HttpContextBase context)
        {
            // **先に読む**（Response.Cookies に足すと、Request.Cookies も書き換わる）
            HttpCookie cookie = context.Request.Cookies[CookieName];
            string cookieValue = (cookie == null) ? null : cookie.Value;

            // 消す（期限を過去にする。属性は書いたときと同じ）
            context.Response.Cookies.Add(ExternalLoginStateCookie.CreateCookie("", DateTime.UtcNow.AddYears(-1)));

            return ExternalLoginStateCookie.Unprotect(cookieValue) ?? new Dictionary<string, string>();
        }

        /// <summary>状態を開く</summary>
        /// <param name="cookieValue">Cookie の値</param>
        /// <returns>状態（**開けない・期限切れなら null**）</returns>
        private static Dictionary<string, string> Unprotect(string cookieValue)
        {
            if (string.IsNullOrEmpty(cookieValue)) return null;

            Dictionary<string, string> payload = null;
            try
            {
                byte[] protectedBytes = HttpServerUtility.UrlTokenDecode(cookieValue);
                if (protectedBytes == null) return null;

                payload = JsonConvert.DeserializeObject<Dictionary<string, string>>(
                    Encoding.UTF8.GetString(MachineKey.Unprotect(protectedBytes, Purpose)), Settings);
            }
            catch (FormatException)
            {
                // 壊れ（Base64 として読めない）
                return null;
            }
            catch (CryptographicException)
            {
                // 書き換え・壊れ・鍵の交換
                return null;
            }
            catch (JsonException)
            {
                return null;
            }

            long exp;
            if (payload == null
                || !payload.ContainsKey(ExpiresKey)
                || !long.TryParse(payload[ExpiresKey], out exp)
                || exp <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                //  **期限の無いもの・期限切れは、無いものとして扱う。**
                return null;
            }

            payload.Remove(ExpiresKey);
            return payload;
        }

        /// <summary>Cookie を作る（属性を揃える）</summary>
        /// <param name="value">値</param>
        /// <param name="expires">期限（UTC）</param>
        /// <returns>HttpCookie</returns>
        /// <remarks>
        /// **`SameSite=None` には `Secure` が要る**（無いと、ブラウザが Cookie を捨てる）。
        /// サンプルの口（`SpRp_RedirectUri`・`SpRp_Saml2AcsUri`）は https である。
        /// </remarks>
        private static HttpCookie CreateCookie(string value, DateTime expires)
        {
            return new HttpCookie(CookieName, value)
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/",
                Expires = expires
            };
        }
    }
}
