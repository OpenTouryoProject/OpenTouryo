#region Apache License
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
#endregion

//**********************************************************************************
//* クラス名        ：AccessTokenVerifyResult
//* クラス日本語名  ：アクセス トークンを検証した結果（理由・種類・主体つき）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/19  玄人 幸道         新規作成（資源サーバの側の確かめと、トークンの種類の見分け。RFC 9068 4・RFC 9700 4.15.1。#825）
//*  2026/12/21  玄人 幸道         返す口の名前を VerifyForResource から Verify に戻したのに合わせた（#851）
//*  2026/12/29  玄人 幸道         確かめた結果からクレームの一覧を作る ToClaims を追加（基盤の Web API の親クラスから取り出した。#854）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Claims;

using Newtonsoft.Json.Linq;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>アクセス トークンを検証した結果（理由・種類・主体つき）</summary>
    /// <remarks>
    /// AccessToken.Verify の、結果を返す版（設定を読む 2 引数の版と、引数で受ける 7 引数の版。#825・#851）が返す。
    /// bool を返す版（Obsolete）は、落ちた理由も、トークンの種類（利用者のトークンか、クライアントだけのトークンか）も分からない。
    /// こちらは、資源サーバが RFC 6750 3.1 の invalid_token を返すための理由と、確かめた後のトークンの中身を持つ。
    ///
    /// **使ってよいかの判断には IsValid だけを使うこと。**
    /// **IsValid が false のときは、Reason のほかの値を入れない**（確かめていない値を、利用者の判断に使わせないため）。
    ///
    /// **利用者として扱ってよいのは、Kind が User のときだけ。**
    /// Kind が Client のトークンの Subject は、クライアントを表す（RFC 9068 2.2）。
    /// Kind が Unknown（種類を見分ける関数を渡さなかった・見分けられなかった）のときに、Subject を利用者として引かないこと
    /// （RFC 9700 4.15.1。汎用認証サイトは、利用者として引いて、client_credentials のトークンで別の利用者になりすませた。MultiPurposeAuthSite#544）。
    /// </remarks>
    public class AccessTokenVerifyResult
    {
        /// <summary>判定の理由</summary>
        /// <remarks>値を足すときは末尾に足す（既存の値の数値を変えないため）。</remarks>
        public enum Reasons : int
        {
            /// <summary>すべて確かめられた（使ってよい）</summary>
            Valid,

            /// <summary>ヘッダの typ が at+jwt（application/at+jwt）でない（RFC 9068 4。requireAtJwt が true のとき）</summary>
            InvalidTyp,

            /// <summary>
            /// 署名を確かめられない（鍵が違う、alg が none・HS*・扱わない alg、alg が鍵の alg と違う、JWT の形でない、JWE を復号できない など。
            /// RFC 9068 4・RFC 8725 3.1。CmnJwtToken.Verify の remarks）
            /// </summary>
            InvalidSignature,

            /// <summary>ペイロードが JSON のオブジェクトとして読めない（RFC 7519 7.2 の 10）</summary>
            Malformed,

            /// <summary>iss が、期待する発行者と完全に一致しない（無い・文字列でないものを含む。RFC 9068 4）</summary>
            InvalidIssuer,

            /// <summary>exp が無い・読めない、または過ぎている（RFC 9068 4・RFC 7519 4.1.4）</summary>
            Expired,

            /// <summary>nbf が読めない、または、時計のずれの許容幅を超えて未来（RFC 7519 4.1.5）</summary>
            NotYetValid,

            /// <summary>aud が、期待する値のいずれも含まない（無い・文字列でも文字列の配列でもないものを含む。RFC 9068 4・RFC 7519 4.1.3）</summary>
            InvalidAudience,

            /// <summary>呼び出し側の失効の確かめ（isRevoked）が、失効したと判定した</summary>
            Revoked
        }

        /// <summary>トークンの種類</summary>
        public enum Kinds : int
        {
            /// <summary>
            /// 見分けられない（種類を見分ける関数を渡さなかった・その関数が見分けられなかった）。
            /// **Subject を利用者として扱わないこと**（RFC 9700 4.15.1）
            /// </summary>
            Unknown,

            /// <summary>利用者が関わるトークン（認可コードのグラントなど）。Subject は利用者を表す</summary>
            User,

            /// <summary>利用者が関わらない、クライアントだけのトークン（client_credentials・JWT Bearer など）。Subject はクライアントを表す（RFC 9068 2.2）</summary>
            Client
        }

        #region 判定

        /// <summary>使ってよいトークンか（使ってよいかの判断には、これだけを使う）</summary>
        public bool IsValid { get; internal set; }

        /// <summary>判定の理由（IsValid が true なら Valid）</summary>
        public Reasons Reason { get; internal set; }

        /// <summary>
        /// トークンの種類（IsValid が false なら Unknown）。
        /// 見分け方は、呼び出し側が渡す関数（認可サーバの約束）で決める。部品は sub から推測しない
        /// </summary>
        public Kinds Kind { get; internal set; }

        #endregion

        #region 確かめた後のトークンの中身（IsValid が true のときだけ入る）

        /// <summary>sub（Kind が User なら利用者、Client ならクライアントを表す。無い・文字列でなければ null）</summary>
        public string Subject { get; internal set; }

        /// <summary>client_id（RFC 9068 2.2。無い・文字列でなければ null）</summary>
        public string ClientId { get; internal set; }

        /// <summary>iss（期待する発行者と一致した値）</summary>
        public string Issuer { get; internal set; }

        /// <summary>aud（文字列なら 1 つ、配列ならその要素）</summary>
        public List<string> Audiences { get; internal set; } = new List<string>();

        /// <summary>
        /// スコープ。scope（空白区切りの文字列。RFC 9068 2.2.3・RFC 8693 4.2）と、
        /// scopes（文字列の配列。汎用認証サイトの形）の両方を読み、重なりを除いて並べる（文字列でないものは読まない）
        /// </summary>
        public List<string> Scopes { get; internal set; } = new List<string>();

        /// <summary>roles（文字列の配列。文字列でない要素は読まない。RFC 9068 2.2.3.1 の roles と、汎用認証サイトの形）</summary>
        public List<string> Roles { get; internal set; } = new List<string>();

        /// <summary>jti（無い・文字列でなければ null）</summary>
        public string Jti { get; internal set; }

        /// <summary>iat（UNIX 秒。無い・読めなければ null）</summary>
        public long? IssuedAt { get; internal set; }

        /// <summary>exp（UNIX 秒）</summary>
        public long? ExpiresAt { get; internal set; }

        /// <summary>nbf（UNIX 秒。無ければ null）</summary>
        public long? NotBefore { get; internal set; }

        /// <summary>
        /// cnf の x5t#S256（クライアント証明書の指紋。RFC 8705 3.1。無ければ null）。
        /// 資源サーバは、TLS のクライアント証明書の指紋と比べる
        /// </summary>
        public string CnfX5tS256 { get; internal set; }

        /// <summary>
        /// cnf の jkt（DPoP の鍵の指紋。RFC 9449 6.1。無ければ null）。
        /// DPoPProof.VerifyForResource の boundJkt に渡す
        /// </summary>
        public string CnfJkt { get; internal set; }

        /// <summary>ペイロード（ほかのクレームを読むため）</summary>
        public JObject Payload { get; internal set; }

        #endregion

        #region クレーム

        /// <summary>確かめた結果から、ClaimsPrincipal に積むクレームの一覧を作る</summary>
        /// <returns>クレームの一覧（次の順。毎回、新しい一覧を返す）</returns>
        /// <remarks>
        /// 基盤の Web API の親クラス（MyBaseAsyncApiController・MyBaseAsyncApiControllerCore）が、
        /// Bearer のアクセス トークンを確かめた後に積むクレームと同じものを、同じ順で作る（#854 で取り出した）。
        ///
        /// 1. ClaimTypes.Name：Subject。**Kind が Client なら入れない**
        ///    （クライアントだけのトークンの sub は、利用者ではなくクライアントを表す。RFC 9700 4.15.1・RFC 9068 2.2。#851）。
        ///    Kind が Unknown（種類を見分けない）なら、従来どおり入れる（後方互換）
        /// 2. ClaimTypes.Role：Roles を「,」で連ねた値
        /// 3. OAuth2AndOIDCConst.UrnScopesClaim：Scopes を「,」で連ねた値
        /// 4. OAuth2AndOIDCConst.UrnAudienceClaim：ペイロードの aud を JToken.ToString() で文字列にした値（配列なら JSON の文字列。従来どおり）
        /// 5. OAuth2AndOIDCConst.UrnTokenKindClaim：Kind の名前（User・Client・Unknown）
        /// 6. OAuth2AndOIDCConst.UrnClientIdClaim：ClientId（無ければ入れない）
        ///
        /// 送信元の IP アドレスなど、要求から取る値は入れない（呼び出し側が、後ろに足す）。
        /// </remarks>
        /// <exception cref="InvalidOperationException">IsValid が false（確かめていない値から、クレームを作らせない）</exception>
        /// <exception cref="ArgumentNullException">
        /// Kind が Client でないのに Subject が null（sub が無い・文字列でない）。
        /// 親クラスは、これを未認証として扱う（取り出す前と同じ。#854）
        /// </exception>
        public List<Claim> ToClaims()
        {
            if (!this.IsValid)
            {
                throw new InvalidOperationException(
                    "AccessTokenVerifyResult.ToClaims は、IsValid が true のときだけ呼べる。");
            }

            List<Claim> claims = new List<Claim>();

            if (this.Kind != Kinds.Client)
            {
                claims.Add(new Claim(ClaimTypes.Name, this.Subject));
            }

            claims.Add(new Claim(ClaimTypes.Role, string.Join(",", this.Roles)));
            claims.Add(new Claim(OAuth2AndOIDCConst.UrnScopesClaim, string.Join(",", this.Scopes)));
            claims.Add(new Claim(OAuth2AndOIDCConst.UrnAudienceClaim, this.Payload[OAuth2AndOIDCConst.aud].ToString()));
            claims.Add(new Claim(OAuth2AndOIDCConst.UrnTokenKindClaim, this.Kind.ToString()));
            if (!string.IsNullOrEmpty(this.ClientId))
            {
                claims.Add(new Claim(OAuth2AndOIDCConst.UrnClientIdClaim, this.ClientId));
            }

            return claims;
        }

        #endregion
    }
}
