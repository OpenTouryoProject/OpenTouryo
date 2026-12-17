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
//* クラス名        ：OAuth2AndOIDCClient（ExtensionGrants）
//* クラス日本語名  ：OAuth2AndOIDCClient（ライブラリ）の拡張グラント・分離フロー（JWT Bearer・Device AuthZ・CIBA）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（OAuth2AndOIDCClient.cs から処理区分ごとに分割した）
//*  2026/10/22  玄人 幸道         CIBAのTokenリクエストに、client_assertionを受ける版を追加
//*                                （private_key_jwt / client_secret_jwt / tls_client_authで取れなかった）
//*  2026/11/04  玄人 幸道         Device AuthZの認可リクエストに、scopeを受ける版を追加（#650）
//*  2026/11/09  玄人 幸道         CIBA の remarks に、空の値で ArgumentNullException になることを書いた（#678 の追補。#680 のレビューの指摘）
//*  2026/11/20  玄人 幸道         JWT Bearer・Device AuthZ・CIBA の各形に、使う HttpClient を指定できる版を追加した（#719）
//*  2026/12/12  玄人 幸道         デバイス フローの 2 つと、authMethod を受ける古い CIBA のトークン要求で、client_id が空なら送らずに ArgumentNullException にした（#784）
//*  2026/12/13  玄人 幸道         request_uri だけを送り、クライアント認証を付けない CibaAuthZRequestAsync（2 つ）を消した
//*                                （CIBA Core 1.0 に無い独自の形で、認証を求める相手には使えない。request と資格情報を受ける版を使う。#788）
//*  2026/12/17  玄人 幸道         デバイス フローの 2 つに、クライアント認証の方式を受ける版を追加した（RFC 8628 3.1・3.4。#810）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using System.Net.Http;

using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>OAuth2AndOIDCClient（ライブラリ）の拡張グラント・分離フロー（JWT Bearer・Device AuthZ・CIBA）</summary>
    public partial class OAuth2AndOIDCClient
    {
        #region JWT Bearer（RFC 7523 2.1）

        /// <summary>
        /// Token2エンドポイントで、
        /// JWT bearer token authorizationグラント種別の要求を行う。</summary>
        /// <param name="token2EndpointUri">Token2エンドポイントのUri</param>
        /// <param name="assertion">string</param>
        /// <returns>結果のJSON文字列</returns>
        public static Task<string> JwtBearerTokenFlowAsync(Uri token2EndpointUri, string assertion)
        {
            return OAuth2AndOIDCClient.JwtBearerTokenFlowAsync(token2EndpointUri, assertion, null);
        }

        /// <summary>
        /// Token2エンドポイントで、
        /// JWT bearer token authorizationグラント種別の要求を行う。（使う HttpClient を指定する版。#719）</summary>
        /// <param name="token2EndpointUri">Token2エンドポイントのUri</param>
        /// <param name="assertion">string</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は JwtBearerTokenFlowAsync(token2EndpointUri, assertion) と同じ。</remarks>
        public static async Task<string> JwtBearerTokenFlowAsync(
            Uri token2EndpointUri, string assertion, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = token2EndpointUri,
            };

            // HttpRequestMessage (Headers & Content)

            // httpRequestMessage.Headers.Authorization = // ヘッダを使わない。

            httpRequestMessage.Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.JwtBearerTokenFlowGrantType },
                    { OAuth2AndOIDCConst.assertion, assertion },
                });

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion

        #region Device AuthZ（RFC 8628）

        /// <summary>Device AuthZの認可リクエスト（WebAPI）</summary>
        /// <param name="deviceAuthZUri">Uri</param>
        /// <param name="clientId">string</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// scope を送らない（client_id だけ）。scope を送るなら、scope を受ける版を使う（#650）。
        ///
        /// **クライアント認証を付けない（パブリック クライアントの版）。** 秘密を持つクライアントは、authMethod を受ける版を使う（RFC 8628 3.1。#810）。
        ///
        /// clientId が空（null も）なら、送らずに ArgumentNullException（RFC 8628 3.1。#784）。2026/12/12 まで、空の client_id を送っていた。
        /// </remarks>
        public static Task<string> DeviceAuthZRequestAsync(Uri deviceAuthZUri, string clientId)
        {
            return OAuth2AndOIDCClient.DeviceAuthZRequestAsync(deviceAuthZUri, clientId, null, null);
        }

        /// <summary>Device AuthZの認可リクエスト（WebAPI。scope を送る版）</summary>
        /// <param name="deviceAuthZUri">Uri</param>
        /// <param name="clientId">string</param>
        /// <param name="scope">scope（空白区切り。null・空なら送らない）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// RFC 8628 3.1 のとおり、scope は任意（中身は RFC 6749 3.3）。
        /// null・空なら載せないので、本文は scope を受けない版と同じ（client_id だけ）になる。
        ///
        /// **認証（id_token・UserInfo）に使うなら、scope に openid を含める。**
        /// 含めないと、得たアクセス トークンで UserInfo を呼べない（insufficient_scope。#650）。
        /// 認可要求をブラウザから出さないので、nonce は無い。id_token は署名・iss・aud・exp で確かめる。
        ///
        /// clientId が空（null も）なら、送らずに ArgumentNullException（RFC 8628 3.1。#784）。2026/12/12 まで、空の client_id を送っていた。
        /// </remarks>
        public static Task<string> DeviceAuthZRequestAsync(Uri deviceAuthZUri, string clientId, string scope)
        {
            return OAuth2AndOIDCClient.DeviceAuthZRequestAsync(deviceAuthZUri, clientId, scope, null);
        }

        /// <summary>Device AuthZの認可リクエスト（WebAPI。scope を送る版。使う HttpClient を指定する版。#719）</summary>
        /// <param name="deviceAuthZUri">Uri</param>
        /// <param name="clientId">string</param>
        /// <param name="scope">scope（空白区切り。null・空なら送らない）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は DeviceAuthZRequestAsync(deviceAuthZUri, clientId, scope) と同じ。
        /// scope を送らないなら、scope に null を渡す（scope を受けない版に HttpClient 版は足さない。
        /// 3 引数目が string の版と、null を渡す呼び出しが曖昧になるため）。
        /// </remarks>
        public static async Task<string> DeviceAuthZRequestAsync(
            Uri deviceAuthZUri, string clientId, string scope, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = deviceAuthZUri,
            };

            if (string.IsNullOrEmpty(clientId)) throw new ArgumentNullException(nameof(clientId)); // 空なら送らない（RFC 8628 3.1。#784）
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.client_id, clientId }
            };

            // scope は任意（RFC 8628 3.1）。無ければ載せない
            if (!string.IsNullOrEmpty(scope))
            {
                body.Add(OAuth2AndOIDCConst.scope, scope);
            }

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>Device AuthZのTokenリクエスト</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="device_code">string</param>    
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// client_id が空（null も）なら、送らずに ArgumentNullException（RFC 8628 3.4。#784）。2026/12/12 まで、空の client_id を送っていた。
        ///
        /// **クライアント認証を付けない（パブリック クライアントの版）。** 秘密を持つクライアントは、authMethod を受ける版を使う（RFC 8628 3.4。#810）。
        /// </remarks>
        public static Task<string> GetAccessTokenByDeviceAuthZAsync(
            Uri tokenEndpointUri, string client_id, string device_code)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(tokenEndpointUri, client_id, device_code, null);
        }

        /// <summary>Device AuthZのTokenリクエスト（使う HttpClient を指定する版。#719）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="device_code">string</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は GetAccessTokenByDeviceAuthZAsync(tokenEndpointUri, client_id, device_code) と同じ。</remarks>
        public static async Task<string> GetAccessTokenByDeviceAuthZAsync(
            Uri tokenEndpointUri, string client_id, string device_code, HttpClient httpClient)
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

            // body
            OAuth2AndOIDCClient.RequireClientId(client_id); // 空なら送らない（RFC 8628 3.4。#784）
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                { OAuth2AndOIDCConst.client_id, client_id },
                { OAuth2AndOIDCConst.device_code, device_code }
            };

            // 認証情報は付けない（パブリック クライアントの版。秘密を持つクライアントは、authMethod を受ける版を使う。#810）

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>Device AuthZの認可リクエスト（WebAPI。クライアント認証の方式を受ける版。#810）</summary>
        /// <param name="deviceAuthZUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="scope">scope（空白区切り。null・空なら送らない）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **秘密を持つクライアント（client_secret・private_key_jwt・tls_client_auth などで登録したもの）は、この版で認証して送る**
        /// （RFC 8628 3.1 : RFC 6749 3.2.1 のクライアント認証を、Token エンドポイントと同じ形で行う）。
        /// client_id だけを送る版は、パブリック クライアントの版として残している（振る舞いは変えていない）。
        ///
        /// 認証の付け方は SetClientAuthentication（PAR・CIBA と同じ）。
        /// client_id は、認証方式が要求するときだけ本文に載せる（client_secret_post / tls_client_auth。
        /// RFC 8628 3.1 は、認証するクライアントに client_id を求めていない）。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を HttpClient プロパティに設定しておく。
        /// scope の扱いは、scope を受ける版と同じ（null・空なら送らない）。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない）。
        /// 知らない方式は ArgumentException。
        /// authMethod に既定値は無い（パブリック クライアントの版と取り違えないよう、方式を明示する）。
        /// </remarks>
        public static Task<string> DeviceAuthZRequestAsync(
            Uri deviceAuthZUri, string client_id, string client_secret, string client_assertion,
            string scope, OAuth2AndOIDCEnum.AuthMethods authMethod)
        {
            return OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                deviceAuthZUri, client_id, client_secret, client_assertion, scope, authMethod, null);
        }

        /// <summary>Device AuthZの認可リクエスト（WebAPI。クライアント認証の方式を受ける版。使う HttpClient を指定する版。#810）</summary>
        /// <param name="deviceAuthZUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="scope">scope（空白区切り。null・空なら送らない）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> DeviceAuthZRequestAsync(
            Uri deviceAuthZUri, string client_id, string client_secret, string client_assertion,
            string scope, OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = deviceAuthZUri,
            };

            // body
            Dictionary<string, string> body = new Dictionary<string, string>();

            // scope は任意（RFC 8628 3.1）。無ければ載せない
            if (!string.IsNullOrEmpty(scope))
            {
                body.Add(OAuth2AndOIDCConst.scope, scope);
            }

            // 認証情報の付加（RFC 8628 3.1 : RFC 6749 3.2.1 のクライアント認証。#810）
            OAuth2AndOIDCClient.SetClientAuthentication(
                httpRequestMessage, body, client_id, client_secret, client_assertion, authMethod, false);

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>Device AuthZのTokenリクエスト（クライアント認証の方式を受ける版。#810）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="device_code">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **秘密を持つクライアントは、この版で認証して送る**（RFC 8628 3.4 : client credentials を発行されたクライアントは、
        /// RFC 6749 3.2.1 のとおり認証しなければならない（MUST））。
        /// client_id だけを送る版は、パブリック クライアントの版として残している（振る舞いは変えていない）。
        ///
        /// 本文は grant_type・device_code と、認証方式が要求するもの（SetClientAuthentication。CIBA の Token 要求と同じ）。
        /// client_id は、認証方式が要求するときだけ本文に載せる（client_secret_post / tls_client_auth）。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を HttpClient プロパティに設定しておく。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない）。
        /// 知らない方式は ArgumentException。authMethod に既定値は無い。
        /// </remarks>
        public static Task<string> GetAccessTokenByDeviceAuthZAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion,
            string device_code, OAuth2AndOIDCEnum.AuthMethods authMethod)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                tokenEndpointUri, client_id, client_secret, client_assertion, device_code, authMethod, null);
        }

        /// <summary>Device AuthZのTokenリクエスト（クライアント認証の方式を受ける版。使う HttpClient を指定する版。#810）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="device_code">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> GetAccessTokenByDeviceAuthZAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion,
            string device_code, OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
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

            // body
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                { OAuth2AndOIDCConst.device_code, device_code }
            };

            // 認証情報の付加（RFC 8628 3.4 : RFC 6749 3.2.1 のクライアント認証。#810）
            OAuth2AndOIDCClient.SetClientAuthentication(
                httpRequestMessage, body, client_id, client_secret, client_assertion, authMethod, false);

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion

        #region CIBA（CIBA Core 1.0）

        /// <summary>FAPI CIBAの認可リクエスト（WebAPI、CIBA Core 1.0 §7.1.1）</summary>
        /// <param name="cibaAuthZUri">Uri（バックチャネル認証エンドポイント）</param>
        /// <param name="requestObject">string（Request Object＝署名付きJWT）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（tls_client_authではnull）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// private_key_jwt / client_secret_jwtには、client_assertionを取るオーバーロードを使用する。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない。#678）。
        /// </remarks>
        public static Task<string> CibaAuthZRequestAsync(
            Uri cibaAuthZUri, string requestObject,
            string client_id, string client_secret,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
        {
            return OAuth2AndOIDCClient.CibaAuthZRequestAsync(
                cibaAuthZUri, requestObject, client_id, client_secret, authMethod, (HttpClient)null);
        }

        /// <summary>FAPI CIBAの認可リクエスト（WebAPI、CIBA Core 1.0 §7.1.1。使う HttpClient を指定する版。#719）</summary>
        /// <param name="cibaAuthZUri">Uri（バックチャネル認証エンドポイント）</param>
        /// <param name="requestObject">string（Request Object＝署名付きJWT）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（tls_client_authではnull）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static Task<string> CibaAuthZRequestAsync(
            Uri cibaAuthZUri, string requestObject,
            string client_id, string client_secret,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            return OAuth2AndOIDCClient.CibaAuthZRequestAsync(
                cibaAuthZUri, requestObject,
                client_id, client_secret, null, authMethod, httpClient);
        }

        /// <summary>FAPI CIBAの認可リクエスト（WebAPI、CIBA Core 1.0 §7.1.1）</summary>
        /// <param name="cibaAuthZUri">Uri（バックチャネル認証エンドポイント）</param>
        /// <param name="requestObject">string（Request Object＝署名付きJWT）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// CIBA Core 1.0 は、署名付きJWTをrequestパラメタで送る形（§7.1.1）を定めており、
        /// バックチャネル認証エンドポイントには、Tokenエンドポイントと同じクライアント認証が要る。
        /// FAPI-CIBAは、この認証にprivate_key_jwt（またはMTLS）を要求する。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない。#678）。
        /// </remarks>
        public static Task<string> CibaAuthZRequestAsync(
            Uri cibaAuthZUri, string requestObject,
            string client_id, string client_secret, string client_assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
        {
            return OAuth2AndOIDCClient.CibaAuthZRequestAsync(
                cibaAuthZUri, requestObject, client_id, client_secret, client_assertion, authMethod, (HttpClient)null);
        }

        /// <summary>FAPI CIBAの認可リクエスト（WebAPI、CIBA Core 1.0 §7.1.1。使う HttpClient を指定する版。#719）</summary>
        /// <param name="cibaAuthZUri">Uri（バックチャネル認証エンドポイント）</param>
        /// <param name="requestObject">string（Request Object＝署名付きJWT）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> CibaAuthZRequestAsync(
            Uri cibaAuthZUri, string requestObject,
            string client_id, string client_secret, string client_assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Post,
                RequestUri = cibaAuthZUri,
            };

            // body
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.request, requestObject }
            };

            // 認証情報の付加
            // （CIBAは、認証方式が要求するパラメタ以外をJWTの外に置けない : CIBA Core 1.0 §7.1.1）
            OAuth2AndOIDCClient.SetClientAuthentication(
                httpRequestMessage, body, client_id, client_secret, client_assertion, authMethod, false);

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>FAPI CIBAのTokenリクエスト</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="auth_req_id">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>     
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// client_secret_basic・client_secret_post で client_id が空（null も）なら、送らずに ArgumentNullException（#784）。2026/12/12 まで、Basic は Authorization ヘッダを付けずに、post は空の client_id で送っていた。
        /// </remarks>
        public static Task<string> GetAccessTokenByCibaAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string auth_req_id,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(
                tokenEndpointUri, client_id, client_secret, auth_req_id, authMethod, (HttpClient)null);
        }

        /// <summary>FAPI CIBAのTokenリクエスト（使う HttpClient を指定する版。#719）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret</param>
        /// <param name="auth_req_id">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> GetAccessTokenByCibaAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string auth_req_id,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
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

            // body
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.CibaGrantType },
                { OAuth2AndOIDCConst.auth_req_id, auth_req_id }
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

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>FAPI CIBAのTokenリクエスト（クライアント認証の方式を問わない）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="auth_req_id">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// FAPI-CIBA は、Tokenエンドポイントのクライアント認証に private_key_jwt（または MTLS）を要求する。
        /// client_assertion を受けない版は client_secret_basic / client_secret_post しか使えず、
        /// 認可リクエスト（CibaAuthZRequestAsync）では使える private_key_jwt で、トークンを取れなかった。
        ///
        /// 認証の付け方は SetClientAuthentication（PAR・CIBA の認可リクエストと同じ）。
        /// client_id は、認証方式が要求するときだけ本文に載せる（client_secret_post / tls_client_auth）。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を HttpClient プロパティに設定しておく。
        /// 既存の版（client_assertion を受けない版）の振る舞いは変えていない。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない。#678）。
        /// </remarks>
        public static Task<string> GetAccessTokenByCibaAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion, string auth_req_id,
            OAuth2AndOIDCEnum.AuthMethods authMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(
                tokenEndpointUri, client_id, client_secret, client_assertion, auth_req_id, authMethod, (HttpClient)null);
        }

        /// <summary>FAPI CIBAのTokenリクエスト（クライアント認証の方式を問わない。使う HttpClient を指定する版。#719）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="auth_req_id">string</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> GetAccessTokenByCibaAsync(
            Uri tokenEndpointUri, string client_id, string client_secret, string client_assertion, string auth_req_id,
            OAuth2AndOIDCEnum.AuthMethods authMethod, HttpClient httpClient)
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

            // body
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.CibaGrantType },
                { OAuth2AndOIDCConst.auth_req_id, auth_req_id }
            };

            // 認証情報の付加
            OAuth2AndOIDCClient.SetClientAuthentication(
                httpRequestMessage, body, client_id, client_secret, client_assertion, authMethod, false);

            httpRequestMessage.Content = new FormUrlEncodedContent(body);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion
    }
}
