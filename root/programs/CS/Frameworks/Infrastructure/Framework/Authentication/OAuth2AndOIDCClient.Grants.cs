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
//* クラス名        ：OAuth2AndOIDCClient（Grants）
//* クラス日本語名  ：OAuth2AndOIDCClient（ライブラリ）の基本フロー（認可コード・PKCE・Client Credentials・ROPC）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（OAuth2AndOIDCClient.cs から処理区分ごとに分割した）
//*  2026/11/07  玄人 幸道         アサーションと code_verifier を一緒に送る GetAccessTokenByCodeWithPkceAsync を追加（#670）
//*  2026/11/08  玄人 幸道         クライアント認証の方式を問わない GetAccessTokenByCodeAsync を追加（private_key_jwt・tls_client_auth。#676）。
//*                                型の並びが同じになるため、private の本体を GetAccessTokenByCodeCoreAsync に改名した
//*  2026/11/08  玄人 幸道         既存の GetAccessTokenByCodeAsync が redirect_uri を HtmlEncode して送っていたのをやめた（受けた値のまま送る。#677）
//*  2026/11/20  玄人 幸道         各形に、使う HttpClient を指定できる版を追加した。private の本体 GetAccessTokenByCodeCoreAsync に HttpClient を渡す（#719）
//*  2026/12/02  玄人 幸道         HttpClient を受ける GetAccessTokenByCodeAsync（3 つ）・GetAccessTokenByCodeWithPkceAsync の await に、
//*                                ConfigureAwait(false) を付けた（net48 の ASP.NET で同期で待つ呼び出し元と待ち合わないように。#727）
//*  2026/12/08  玄人 幸道         PKCE の版（code_verifier を受ける GetAccessTokenByCodeAsync）が、client_secret を渡されても送らなかったのを直した。
//*                                秘密が在れば SetClientAuthentication で認証を付ける（client_secret_basic・client_secret_post。#758）
//*  2026/12/12  玄人 幸道         認可コード（client_id・client_secret を受ける版）・Client Credentials・ROPC で、client_id が空なら送らずに ArgumentNullException にした（#784）
//*  2026/12/13  玄人 幸道         アサーションを受ける GetAccessTokenByCodeAsync（2 つ）が authMethod を受けるが private_key_jwt しか使えないので、
//*                                authMethod を受けない版（2 つ）を足し、古い版を Obsolete（警告）にした（#788）
//*  2026/12/30  玄人 幸道         GetAccessTokenByCodeCoreAsync の XML コメントに、足りなかった httpClient の param を足した（CS1573。#871）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using System.Net.Http;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>OAuth2AndOIDCClient（ライブラリ）の基本フロー（認可コード・PKCE・Client Credentials・ROPC）</summary>
    public partial class OAuth2AndOIDCClient
    {
        #region Authorization Code（RFC 6749 4.1）

        /// <summary>
        /// Authentication Code : codeからAccess Tokenを取得する。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// client_secret_basic・client_secret_post で client_id が空（null も）なら、送らずに ArgumentNullException（#784）。2026/12/12 まで、Basic は Authorization ヘッダを付けずに、post は空の client_id で送っていた。
        /// </remarks>
        public static Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string redirect_uri, string code,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                tokenEndpointUri, client_id, client_secret, redirect_uri, code, authMethod, (HttpClient)null);
        }

        /// <summary>
        /// Authentication Code : codeからAccess Tokenを取得する。（使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string redirect_uri, string code,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            return await OAuth2AndOIDCClient.GetAccessTokenByCodeCoreAsync(
                tokenEndpointUri, client_id, client_secret, redirect_uri, code, null, null, authMethod, httpClient).ConfigureAwait(false);
        }

        /// <summary>
        ///PKCE : code, code_verifierからAccess Tokenを取得する。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 本文は grant_type・code・code_verifier・redirect_uri（RFC 7636 §4.5）と、クライアントの識別・認証。
        /// - **client_secret が空**（秘密を持たない公開クライアント）：client_id を本文で送る（RFC 6749 §4.1.3）。
        ///   authMethod が client_secret_post・client_secret_basic のどちらでも同じ
        /// - **client_secret が在る**：PKCE を併用しても、クライアント認証を付ける（RFC 6749 §3.2.1。#758）。
        ///   client_secret_post は本文に client_id・client_secret、client_secret_basic は Authorization ヘッダ（RFC 6749 §2.3.1）。
        ///   付け方は PKCE を使わない版と同じ（SetClientAuthentication）
        /// - tls_client_auth は client_id を本文で送る（証明書は TLS の層。RFC 8705 §2）
        /// - アサーションで認証するなら、GetAccessTokenByCodeWithPkceAsync か、client_assertion を受ける版を使う
        ///   （この版で private_key_jwt・client_secret_jwt を渡すと、client_assertion が無いので ArgumentNullException。送らない）
        ///
        /// #758 の前は、client_secret を渡しても送らず（client_id だけ）、client_secret_basic は ArgumentException だった。
        ///
        /// client_secret_basic・client_secret_post で client_id が空（null も）なら、秘密の有無によらず、送らずに ArgumentNullException（#784。秘密が在れば #758 から）。2026/12/12 まで、秘密が空なら空の client_id を送っていた。
        /// </remarks>
        public static Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string redirect_uri, string code, string code_verifier,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_post)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                tokenEndpointUri, client_id, client_secret, redirect_uri, code, code_verifier, authMethod, (HttpClient)null);
        }

        /// <summary>
        ///PKCE : code, code_verifierからAccess Tokenを取得する。（使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string redirect_uri, string code, string code_verifier,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            return await OAuth2AndOIDCClient.GetAccessTokenByCodeCoreAsync(
                tokenEndpointUri, client_id, client_secret, redirect_uri, code, code_verifier, null, authMethod, httpClient).ConfigureAwait(false);
        }

        /// <summary>
        /// FAPI1 : code, assertion（private_key_jwt）からAccess Tokenを取得する。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="assertion">assertion（private_key_jwt のクライアント認証のアサーション）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる（#788）。クライアント認証は private_key_jwt（RFC 7523 §2.2）。
        /// アサーションは、RFC 7523 §2.2 のclient_assertion_type ＋ client_assertionと、
        /// 従来のassertionの両方で送る。どちらを読む認可サーバにも繋がる。client_id は送らない。
        ///
        /// ほかの方式（client_secret_jwt・tls_client_auth など）や、従来の assertion を送らない形は、
        /// client_assertion を受ける版（クライアント認証の方式を問わない版。#676）を使う。
        /// PKCE を併用するなら GetAccessTokenByCodeWithPkceAsync を使う。
        /// </remarks>
        public static Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string assertion)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                tokenEndpointUri, redirect_uri, code, assertion, (HttpClient)null);
        }

        /// <summary>
        /// FAPI1 : code, assertion（private_key_jwt）からAccess Tokenを取得する。（使う HttpClient を指定する版）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="assertion">assertion（private_key_jwt のクライアント認証のアサーション）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる（#788）。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// **型の無い null を渡すと、client_id などを受ける 5 つの文字列の版と曖昧になる**ので、(HttpClient)null と書く。
        /// </remarks>
        public static async Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string assertion, HttpClient httpClient)
        {
            return await OAuth2AndOIDCClient.GetAccessTokenByCodeCoreAsync(
                tokenEndpointUri, null, null, redirect_uri, code, null, assertion,
                OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, httpClient).ConfigureAwait(false);
        }

        /// <summary>
        /// FAPI1 : code, assertionからAccess Tokenを取得する（authMethod を受ける古い版）。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="assertion">assertion</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods（**private_key_jwt だけ。ほかは ArgumentException**）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// **authMethod を受けるが、使えるのは private_key_jwt だけ**なので、authMethod を受けない版を足し、この版は Obsolete にした
        /// （4.0 で消す。#788）。private_key_jwt なら、authMethod を受けない版を呼ぶ（送る本文は同じ）。
        /// ほかの方式は、送らずに ArgumentException（今までと同じ）。ほかの方式で送るなら、client_assertion を受ける版（#676）を使う。
        /// </remarks>
        [Obsolete("Only private_key_jwt can be used with this overload, please use the overload that does not receive the authMethod instead.")]
        public static Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.private_key_jwt)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                tokenEndpointUri, redirect_uri, code, assertion, authMethod, (HttpClient)null);
        }

        /// <summary>
        /// FAPI1 : code, assertionからAccess Tokenを取得する。（authMethod を受ける古い版。使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="assertion">assertion</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods（**private_key_jwt だけ。ほかは ArgumentException**）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 動作は、HttpClient を受けない同じ引数の版と同じ。Obsolete（4.0 で消す。#788）。
        /// authMethod を受けない版（tokenEndpointUri, redirect_uri, code, assertion, httpClient）を使う。
        /// </remarks>
        [Obsolete("Only private_key_jwt can be used with this overload, please use the overload that does not receive the authMethod instead.")]
        public static async Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            if (authMethod == OAuth2AndOIDCEnum.AuthMethods.private_key_jwt)
            {
                // 新しい版に寄せる（#788）
                return await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    tokenEndpointUri, redirect_uri, code, assertion, httpClient).ConfigureAwait(false);
            }

            // ほかの方式は、今までどおり本体で断る（ArgumentException。送らない）
            return await OAuth2AndOIDCClient.GetAccessTokenByCodeCoreAsync(
                tokenEndpointUri, null, null, redirect_uri, code, null, assertion, authMethod, httpClient).ConfigureAwait(false);
        }

        /// <summary>
        /// PKCE ＋ アサーション : code, code_verifier, assertionからAccess Tokenを取得する。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier（必須）</param>
        /// <param name="assertion">assertion（クライアント認証のアサーション。必須）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// **private_key_jwt（RFC 7523 §2.2）でクライアント認証し、PKCE（RFC 7636 §4.5）の code_verifier も送る**（#670）。
        /// code_challenge を付けて認可を求めたコードは、トークン要求で code_verifier が要るため、
        /// アサーションで認証するクライアントが PKCE を併用するときに使う。
        ///
        /// - 本文は、アサーションの版（code・assertion を受ける GetAccessTokenByCodeAsync）と同じで、code_verifier を足したもの。
        ///   アサーションは client_assertion_type ＋ client_assertion と、従来の assertion の両方で送る
        /// - **code_verifier・assertion は、どちらも必須**（空なら ArgumentNullException。送らない）。
        ///   PKCE を使わないなら、アサーションの版を使う
        /// - **認証の方法（authMethod）は受けない。** 本文の形は、アサーションを共有鍵で署名した client_secret_jwt でも同じで、
        ///   どちらになるかは、呼び出し側が作るアサーション（alg と鍵）で決まる
        /// - **既存の版と同じ名前にしなかった**のは、(Uri, string × 4, AuthMethods) の版がすでに在り、
        ///   引数の型の並びが同じ版を足せないため（引数名と既定値は、シグネチャに含まれない）
        /// </remarks>
        public static Task<string> GetAccessTokenByCodeWithPkceAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string code_verifier, string assertion)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(
                tokenEndpointUri, redirect_uri, code, code_verifier, assertion, null);
        }

        /// <summary>
        /// PKCE ＋ アサーション : code, code_verifier, assertionからAccess Tokenを取得する。（使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier（必須）</param>
        /// <param name="assertion">assertion（クライアント認証のアサーション。必須）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ（code_verifier・assertion が空なら ArgumentNullException）。</remarks>
        public static async Task<string> GetAccessTokenByCodeWithPkceAsync(
            Uri tokenEndpointUri, string redirect_uri, string code, string code_verifier, string assertion,
            HttpClient httpClient)
        {
            if (string.IsNullOrEmpty(code_verifier))
            {
                throw new ArgumentNullException(nameof(code_verifier));
            }
            if (string.IsNullOrEmpty(assertion))
            {
                throw new ArgumentNullException(nameof(assertion));
            }

            return await OAuth2AndOIDCClient.GetAccessTokenByCodeCoreAsync(
                tokenEndpointUri, null, null, redirect_uri, code, code_verifier, assertion,
                OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, httpClient).ConfigureAwait(false);
        }

        /// <summary>
        /// code（と code_verifier）からAccess Tokenを取得する（クライアント認証の方式を問わない）。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier（PKCE。空なら送らない）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods（既定値は無い。必ず指定する）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// **private_key_jwt と tls_client_auth でも引き換えられる**（#676）。
        /// FAPI 2.0 Security Profile（5.3.2.1 の 6）は、認可サーバがクライアントを MTLS か private_key_jwt で認証することを求める。
        ///
        /// - 認証の付け方は SetClientAuthentication（PAR・CIBA と同じ）。client_id は、認証方式が要求するときだけ本文に載せる
        ///   （client_secret_post / tls_client_auth）
        /// - アサーションは RFC 7523 §2.2 の client_assertion_type ＋ client_assertion だけで送る
        ///   （アサーションを受ける既存の版は、従来の assertion も送る。この版は送らない）
        /// - **code_verifier が空なら送らない**（PKCE を使わない引き換えにも使える）
        /// - **redirect_uri は、受けた値をそのまま送る**（RFC 6749 §4.1.3。認可要求と同じ値であること。既存の版も同じ。#677）
        /// - **空では認証として成り立たない値は、送る前に ArgumentNullException**（jwt 系は client_assertion、client_secret_* と
        ///   tls_client_auth は client_id）。client_secret は検査しない（公開クライアントが client_id だけを送る使い方がある）
        /// - tls_client_auth では、クライアント証明書を載せた HttpClient を HttpClient プロパティに設定しておく
        /// - **引数の順は、既存の版と違う**（client_id・client_secret・client_assertion を先に置く。GetAccessTokenByCibaAsync と同じ）。
        ///   PKCE を受ける既存の版（code_verifier を 6 番目に受ける版）と取り違えないよう、名前付き引数で書くことを勧める
        /// - PKCE を受けない形を同じ名前で足さなかったのは、既存の (Uri, string × 5, AuthMethods) の版と型の並びが同じになるため
        /// - 既存の版の振る舞いは変えていない
        /// </remarks>
        public static Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion,
            string redirect_uri, string code, string code_verifier,
            OAuth2AndOIDCEnum.AuthMethods authMethod)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                tokenEndpointUri, client_id, client_secret, client_assertion, redirect_uri, code, code_verifier,
                authMethod, null);
        }

        /// <summary>
        /// code（と code_verifier）からAccess Tokenを取得する（クライアント認証の方式を問わない。使う HttpClient を指定する版。#719）。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier（PKCE。空なら送らない）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods（既定値は無い。必ず指定する）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> GetAccessTokenByCodeAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion,
            string redirect_uri, string code, string code_verifier,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            // body（RFC 6749 §4.1.3）
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.AuthorizationCodeGrantType },
                { OAuth2AndOIDCConst.code, code },
                { OAuth2AndOIDCConst.redirect_uri, redirect_uri },
            };

            // PKCE（RFC 7636 §4.5）
            if (!string.IsNullOrEmpty(code_verifier))
            {
                body.Add(OAuth2AndOIDCConst.code_verifier, code_verifier);
            }

            // 認証情報を付けて送る（OAuth2AndOIDCClient.TokenManagement.cs）
            //   公開クライアントの扱い（#768）は入れない（振る舞いを変えない。公開クライアントは PKCE の版を使う。#758）
            return await OAuth2AndOIDCClient.PostWithClientAuthenticationAsync(
                tokenEndpointUri, body, client_id, client_secret, client_assertion, authMethod, httpClient, false).ConfigureAwait(false);
        }

        /// <summary>
        /// code, etc. からAccess Tokenを取得する。
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="code">code</param>
        /// <param name="code_verifier">code_verifier</param>
        /// <param name="assertion">assertion</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// redirect_uri は、受けた値をそのまま送る（RFC 6749 §4.1.3。認可要求と同じ値であること）。
        /// フォームのエンコードは FormUrlEncodedContent が行う。
        /// 以前は HtmlEncode してから送っており、&amp; などを含む redirect_uri では値が変わっていた（#677）。
        /// </remarks>
        private static async Task<string> GetAccessTokenByCodeCoreAsync(Uri tokenEndpointUri,
            string client_id, string client_secret, string redirect_uri,
            string code, string code_verifier, string assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            // 4.1.3.  アクセストークンリクエスト
            // http://openid-foundation-japan.github.io/rfc6749.ja.html#token-req

            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = tokenEndpointUri,
            };

            if (string.IsNullOrEmpty(code_verifier) && string.IsNullOrEmpty(assertion))
            {
                // 通常のアクセストークン・リクエスト
                Dictionary<string, string> body = new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.AuthorizationCodeGrantType },
                    { OAuth2AndOIDCConst.code, code },
                    { OAuth2AndOIDCConst.redirect_uri, redirect_uri },
                };

                // 認証情報の付加
                if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
                {
                    OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（#784）
                    httpRequestMessage.Headers.Authorization
                        = AuthenticationHeader.CreateBasicAuthenticationHeaderValue(client_id, client_secret);
                }
                else if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_post)
                {
                    OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（#784）
                    body.Add(OAuth2AndOIDCConst.client_id, client_id);
                    body.Add(OAuth2AndOIDCConst.client_secret, client_secret);
                }
                else
                {
                    throw new ArgumentException(
                        PublicExceptionMessage.ARGUMENT_INCORRECT, "authMethod");
                }

                httpRequestMessage.Content = new FormUrlEncodedContent(body);
            }
            else if (!string.IsNullOrEmpty(code_verifier) && string.IsNullOrEmpty(assertion))
            {
                // OAuth PKCEのアクセストークン・リクエスト（RFC 7636 §4.5）
                Dictionary<string, string> body = new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.AuthorizationCodeGrantType },
                    { OAuth2AndOIDCConst.code, code },
                    { OAuth2AndOIDCConst.code_verifier, code_verifier },
                    { OAuth2AndOIDCConst.redirect_uri, redirect_uri },
                };

                if (string.IsNullOrEmpty(client_secret)
                    && (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_post
                        || authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_basic))
                {
                    // 秘密を持たない公開クライアント：client_id だけを送る（RFC 6749 §4.1.3。秘密が空なら省いてよい：§2.3.1）
                    OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（#784）
                    body.Add(OAuth2AndOIDCConst.client_id, client_id);
                }
                else
                {
                    // **秘密を持つクライアントは、PKCE を併用しても認証する**（RFC 6749 §3.2.1。#758）。
                    //   以前は client_secret_post でも client_secret を送らず（client_id だけ）、
                    //   client_secret_basic は ArgumentException だった。
                    //   付け方は PKCE を使わない版・#676 の版と同じ SetClientAuthentication による
                    //   （basic はヘッダ、post は本文。知らない方式・空の値は送る前に例外）。
                    OAuth2AndOIDCClient.SetClientAuthentication(
                        httpRequestMessage, body, client_id, client_secret, null, authMethod, false);
                }

                httpRequestMessage.Content = new FormUrlEncodedContent(body);
            }
            else if (!string.IsNullOrEmpty(assertion) &&
                authMethod == OAuth2AndOIDCEnum.AuthMethods.private_key_jwt)
            {
                // FAPI1のアクセストークン・リクエスト
                //
                // クライアント認証のアサーションは、RFC 7523 §2.2 では
                // client_assertion_type ＋ client_assertion で送る。
                // 従来のassertionしか読まない認可サーバも在るため、両方送る。
                // grant_typeはauthorization_codeなので、
                // JWT Bearerグラント（§2.1）のassertionとして解釈されることはない。
                Dictionary<string, string> body = new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.AuthorizationCodeGrantType },
                    { OAuth2AndOIDCConst.code, code },
                    { OAuth2AndOIDCConst.assertion, assertion },
                    { OAuth2AndOIDCConst.client_assertion_type, OAuth2AndOIDCConst.JwtBearerClientAssertionType },
                    { OAuth2AndOIDCConst.client_assertion, assertion },
                    { OAuth2AndOIDCConst.redirect_uri, redirect_uri },
                };

                // **PKCE を併用するなら、code_verifier も送る**（RFC 7636 §4.5。#670）。
                //   ここに code_verifier を持って来るのは GetAccessTokenByCodeWithPkceAsync だけ
                //   （アサーションの版は null を渡す）なので、既存の版の本文は変わらない。
                if (!string.IsNullOrEmpty(code_verifier))
                {
                    body.Add(OAuth2AndOIDCConst.code_verifier, code_verifier);
                }

                httpRequestMessage.Content = new FormUrlEncodedContent(body);
            }
            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT, "code_verifier, assertion, authMethod");
            }

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion

        #region PKCE（RFC 7636）

        /// <summary>
        /// code_challenge_method=S256
        /// BASE64URL-ENCODE(SHA256(ASCII(code_verifier)))</summary>
        /// <param name="code_verifier">string</param>
        /// <returns>code_challenge</returns>
        public static string PKCE_S256_CodeChallengeMethod(string code_verifier)
        {
            return CustomEncode.ToBase64UrlString(GetHash.GetHashBytes(CustomEncode.StringToByte(
                code_verifier, CustomEncode.us_ascii), EnumHashAlgorithm.SHA256));
        }

        #endregion

        #region Client Credentials（RFC 6749 4.4）

        /// <summary>
        /// Client Credentials Grant
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">string</param>
        /// <param name="client_secret">string</param>
        /// <param name="scopes">string</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// client_id が空（null も）なら、送らずに ArgumentNullException（#784）。2026/12/12 まで、Authorization ヘッダを付けずに送っていた。
        /// </remarks>
        public static Task<string> ClientCredentialsGrantAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string scopes)
        {
            return OAuth2AndOIDCClient.ClientCredentialsGrantAsync(tokenEndpointUri, client_id, client_secret, scopes, null);
        }

        /// <summary>
        /// Client Credentials Grant（使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">string</param>
        /// <param name="client_secret">string</param>
        /// <param name="scopes">string</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> ClientCredentialsGrantAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string scopes, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = tokenEndpointUri,
            };

            // HttpRequestMessage (Headers & Content)
            OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（#784）
            httpRequestMessage.Headers.Authorization = 
                AuthenticationHeader.CreateBasicAuthenticationHeaderValue(client_id, client_secret);

            httpRequestMessage.Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.ClientCredentialsGrantType },
                    { OAuth2AndOIDCConst.scope, scopes },
                });

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion

        #region Resource Owner Password Credentials（RFC 6749 4.3）

        /// <summary>
        /// Resource Owner Password Credentials Grant
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="userId">userId</param>
        /// <param name="password">password</param>
        /// <param name="scopes">scopes</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// client_id が空（null も）なら、送らずに ArgumentNullException（#784）。2026/12/12 まで、Authorization ヘッダを付けずに送っていた。
        /// </remarks>
        public static Task<string> ResourceOwnerPasswordCredentialsGrantAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string userId, string password, string scopes)
        {
            return OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync(
                tokenEndpointUri, client_id, client_secret, userId, password, scopes, null);
        }

        /// <summary>
        /// Resource Owner Password Credentials Grant（使う HttpClient を指定する版。#719）
        /// </summary>
        /// <param name="tokenEndpointUri">TokenエンドポイントのUri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="userId">userId</param>
        /// <param name="password">password</param>
        /// <param name="scopes">scopes</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> ResourceOwnerPasswordCredentialsGrantAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string userId, string password, string scopes,
            HttpClient httpClient)
        {
            // 4.1.3.  アクセストークンリクエスト
            // http://openid-foundation-japan.github.io/rfc6749.ja.html#token-req

            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = tokenEndpointUri,
            };

            // HttpRequestMessage (Headers & Content)
            OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（#784）
            httpRequestMessage.Headers.Authorization = 
                AuthenticationHeader.CreateBasicAuthenticationHeaderValue(client_id, client_secret);

            httpRequestMessage.Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.ResourceOwnerPasswordCredentialsGrantType },
                    { "username", userId },
                    { "password", password },
                    { OAuth2AndOIDCConst.scope, scopes },
                });

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion
    }
}
