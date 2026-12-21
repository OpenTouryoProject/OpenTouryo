//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//**********************************************************************************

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
//* クラス名        ：OAuth2AndOIDCParams
//* クラス日本語名  ：OAuth2とOIDCの各種パラメタ
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/09/06  西野 大介         新規作成
//*  2020/06/19  西野 大介         GetConfigSectionメソッドを廃止に伴う変更
//*                                GetConfigSection → GetAnyConfigSection
//*  2026/09/25  玄人 幸道         AuthRequestPushUri（PARエンドポイント）を追加
//*  2026/10/12  玄人 幸道         ClientIDsは、未設定なら空のリストを返すようにした（#603）
//*  2026/11/06  玄人 幸道         JwkSetUri・RequestObjectRegUri・AuthRequestPushUri の設定キーを、
//*                                SpRp_JwkSetUri・SpRp_RequestObjectRegUri・SpRp_AuthRequestPushUri に改名した（相手の口の URL。
//*                                改名前の名前は、汎用認証サイトが認可サーバ自身の口のパスとして使うので読まない。#666）
//*  2026/12/17  玄人 幸道         RequireAtJwt（設定 OAuth2AndOidcRequireAtJwt。アクセス トークンの typ が at+jwt であることを求めるか）を足した（RFC 9068 4。#805）
//*  2026/12/17  玄人 幸道         RequireHttps（設定 OAuth2AndOidcRequireHttps。送り先の URL が https かを確かめるか）を足した（RFC 6749 10.8 など。#806）
//*  2026/12/17  玄人 幸道         RequireHttps が、鍵・メタデータの取得にも掛かることを remarks に書いた（#811）
//*  2026/12/21  玄人 幸道         TokenKindRule（設定 OAuth2AndOidcTokenKindRule。アクセス トークンの種類を見分ける規則）を足した（#851）
//**********************************************************************************

using System;
using System.Collections.Generic;

#if NETSTD
using Microsoft.Extensions.Configuration;
#else
using Newtonsoft.Json;
#endif

using Touryo.Infrastructure.Framework.Exceptions;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>OAuth2とOIDCの各種パラメタ</summary>
    public class OAuth2AndOIDCParams
    {
        #region パラメタ関連

        /// <summary>ClientID</summary>
        public static string ClientID
        {
            get
            {
                return GetConfigParameter.GetConfigValue("OAuth2AndOidcClientID");
            }
        }

        /// <summary>ClientSecret</summary>
        public static string ClientSecret
        {
            get
            {
                return GetConfigParameter.GetConfigValue("OAuth2AndOidcSecret");
            }
        }

        /// <summary>Audience</summary>
        public static string Audience
        {
            get
            {
                return GetConfigParameter.GetConfigValue("OAuth2AndOidcAudience");
            }
        }

        /// <summary>ClientIDs</summary>
        /// <remarks>未設定なら空のリストを返す（#603。null だと aud の確認で例外になっていた）</remarks>
        public static List<string> ClientIDs
        {
            get
            {
                List<string> clientIDs = null;
#if NETSTD
                clientIDs = GetConfigParameter.GetAnyConfigSection(
                    "appSettings:OAuth2AndOidcClientIDs").Get<List<string>>();
#else
                string value = GetConfigParameter.GetConfigValue("OAuth2AndOidcClientIDs");
                if (!string.IsNullOrEmpty(value))
                {
                    clientIDs = JsonConvert.DeserializeObject<List<string>>(value);
                }
#endif
                return clientIDs ?? new List<string>();
            }
        }

        /// <summary>RequireAtJwt（アクセス トークンのヘッダの typ が at+jwt であることを求めるか）</summary>
        /// <remarks>
        /// 設定のキーは OAuth2AndOidcRequireAtJwt。設定を読む AccessToken.Verify（基盤の Web API）が使う（RFC 9068 4。#805）。
        /// 無ければ false（typ を見ない。従来どおり）。true / false 以外は FrameworkException。
        /// true にすると、同じ発行者の ID トークンなど、typ が at+jwt でない JWT を、アクセス トークンとして受けない。
        /// </remarks>
        public static bool RequireAtJwt
        {
            get
            {
                const string key = "OAuth2AndOidcRequireAtJwt";
                string value = GetConfigParameter.GetConfigValue(key);

                if (string.IsNullOrEmpty(value))
                {
                    return false;
                }

                bool require;
                if (!bool.TryParse(value, out require))
                {
                    throw new FrameworkException(
                        FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[0],
                        String.Format(FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[1], key));
                }

                return require;
            }
        }

        /// <summary>TokenKindRule（アクセス トークンの種類（利用者か、クライアントだけか）を見分ける規則）</summary>
        /// <remarks>
        /// 設定のキーは OAuth2AndOidcTokenKindRule。AccessToken.KindByRule() が読み、基盤の Web API（MyBaseAsyncApiController）が使う（RFC 9700 4.15.1。#851）。
        /// 値は "BooleanClaim:&lt;クレーム&gt;"（汎用認証サイトは BooleanClaim:urn:mpas:client_token）か "PresenceClaim:&lt;クレーム&gt;"（Keycloak は PresenceClaim:client_id）。
        /// **認可サーバの約束で決める。** 無ければ空（見分けない。基盤の Web API は従来どおり sub を利用者の名前にする。
        /// **設定しないと、クライアントだけのトークンの sub も利用者の名前になる**ので、client credentials を出す認可サーバなら設定する）。
        /// 形が違えば FrameworkException。
        /// </remarks>
        public static string TokenKindRule
        {
            get
            {
                const string key = "OAuth2AndOidcTokenKindRule";
                string value = GetConfigParameter.GetConfigValue(key);

                if (string.IsNullOrEmpty(value))
                {
                    return "";
                }

                try
                {
                    AccessToken.KindByRule(value);
                }
                catch (ArgumentException)
                {
                    throw new FrameworkException(
                        FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[0],
                        String.Format(FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[1], key));
                }

                return value;
            }
        }

        /// <summary>RequireHttps（OAuth2AndOIDCClient が、資格情報・トークンを送る前と、鍵・メタデータを取る前に、URL が https かを確かめるか）</summary>
        /// <remarks>
        /// 設定のキーは OAuth2AndOidcRequireHttps。無ければ true（確かめる。#806）。true / false 以外は FrameworkException。
        /// 鍵・メタデータの取得（JWK Set・discovery・SAML2 のメタデータ）にも掛かる（#811。名前は OAuth2AndOidc だが、SAML2Metadata.GetAsync も含む）。
        /// 送る口は ArgumentException、取る口は取りに行かずに空（取れなかったとき）を返す。
        /// 確かめるときも、ループバックの http（localhost・127.0.0.0/8・[::1]）は通す（UriOperator.IsHttpsOrLoopback。開発と試験のため）。
        /// false は、TLS を前段で終える構成などで、http の送り先にしか届かない配備のためのもの
        /// （RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2、OIDC Discovery 7.1 の TLS の MUST、SAML Metadata 4 の SHOULD から外れる）。
        /// net10.0 で構成を初期化していない（InitConfiguration を呼んでいない）ときも、無いものとして true を返す
        /// （OAuth2AndOIDCClient は、#806 まで設定を読まなかったので、構成を持たないアプリからも使われる）。
        /// </remarks>
        public static bool RequireHttps
        {
            get
            {
                const string key = "OAuth2AndOidcRequireHttps";

#if NETSTD
                if (GetConfigParameter.Configuration == null)
                {
                    return true;
                }
#endif
                string value = GetConfigParameter.GetConfigValue(key);

                if (string.IsNullOrEmpty(value))
                {
                    return true;
                }

                bool require;
                if (!bool.TryParse(value, out require))
                {
                    throw new FrameworkException(
                        FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[0],
                        String.Format(FrameworkExceptionMessage.ERROR_IN_WRITING_OF_FX_SWITCH2[1], key));
                }

                return require;
            }
        }

        #endregion

        #region Jwk関連

        /// <summary>JwkSetFilePath</summary>
        public static string JwkSetFilePath
        {
            get
            {
                return GetConfigParameter.GetConfigValue("JwkSetFilePath");
            }
        }

        /// <summary>JwkSetUri（相手の OP の JWK Set の URL）</summary>
        /// <remarks>
        /// **設定のキーは SpRp_JwkSetUri**（#666 で改名した。相手の値なので、ほかの SpRp_* に揃えた）。プロパティ名は変えていない。
        /// **改名前の JwkSetUri は読まない**（汎用認証サイトが認可サーバ自身の口のパスとして使い、
        /// 自己テストのクライアントと 1 つの環境に共存しうるため。CmnClientParams.RenamedKeys の remarks）。
        /// JwkSetStore と、RemoteJwkSetStore.GetJwkAsync(kid) が読む。空なら JwkSetStore は空の JWK Set を持つ（検証は鍵が無く失敗する）。
        /// </remarks>
        public static string JwkSetUri
        {
            get
            {
                return GetConfigParameter.GetConfigValue("SpRp_JwkSetUri");
            }
        }

        /// <summary>JwkSetUpdateIntervalInSeconds</summary>
        public static int JwkSetUpdateIntervalInSeconds
        {
            get
            {
                string tmp = GetConfigParameter.GetConfigValue("JwkSetUpdateIntervalInSeconds");
                if (string.IsNullOrEmpty(tmp))
                {
                    return 10;
                }
                else
                {
                    return int.Parse(tmp);
                }
            }
        }

        #endregion

        #region FAPI2関連
        /// <summary>
        /// FAPI2のRequestObject登録エンドポイント 
        /// </summary>
        /// <remarks>
        /// **相手（OP）の口の URL**（クライアント役の値）。フレームワークの中では読まない。
        /// **設定のキーは SpRp_RequestObjectRegUri**（#666 で改名した。相手の値なので、ほかの SpRp_* に揃えた）。
        /// **改名前の RequestObjectRegUri は読まない**（JwkSetUri と同じ理由）。
        /// 認可サーバ自身の口のパスは、この値に置かない（汎用認証サイトは自分の設定で持つ）。
        /// </remarks>
        public static string RequestObjectRegUri
        {
            get
            {
                return GetConfigParameter.GetConfigValue("SpRp_RequestObjectRegUri");
            }
        }

        /// <summary>
        /// PAR（RFC 9126）のエンドポイント
        /// （Discoveryのpushed_authorization_request_endpoint）
        /// </summary>
        /// <remarks>
        /// **相手（OP）の口の URL**（クライアント役の値）。フレームワークの中では読まない。
        /// **設定のキーは SpRp_AuthRequestPushUri**（#666 で改名した。相手の値なので、ほかの SpRp_* に揃えた）。
        /// **改名前の AuthRequestPushUri は読まない**（JwkSetUri と同じ理由）。
        /// 認可サーバ自身の口のパスは、この値に置かない（汎用認証サイトは自分の設定で持つ）。
        /// </remarks>
        public static string AuthRequestPushUri
        {
            get
            {
                return GetConfigParameter.GetConfigValue("SpRp_AuthRequestPushUri");
            }
        }
        #endregion
    }
}
