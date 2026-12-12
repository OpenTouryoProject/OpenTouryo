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
//* クラス名        ：PublicClientTokens
//* クラス日本語名  ：秘密を持たない公開クライアント（device・pkce）の、refresh_token での更新と取り消し
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/11  玄人 幸道         新規作成（#768）
//**********************************************************************************

using System;
using System.Threading.Tasks;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Framework.Authentication;

namespace SpRp_CLI
{
    /// <summary>公開クライアントの、refresh_token での更新と取り消し</summary>
    /// <remarks>
    /// **`device`・`pkce` は秘密を持たない公開クライアント**なので、**client_secret を空にし、方式に client_secret_post を指定する。**
    /// 部品（`OAuth2AndOIDCClient`）は、**認証を付けず、本文に client_id だけを送る**（RFC 6749 §2.3.1・§3.2.1。#768）。
    ///
    /// | 段 | すること |
    /// |---|---|
    /// | 更新（RFC 6749 §6） | 応答に id_token があれば検証し、sub が最初の id_token と同じかを見る（OpenID Connect Core 1.0 §12.2） |
    /// | UserInfo | 新しい access_token で呼び、sub が同じかを見る（更新した access_token が使えること） |
    /// | 取り消し（RFC 7009 §2.1・§5） | 最後に得た refresh_token を取り消し、**それで更新できなくなったか**を見る（RFC 7009 §2.1 : 取り消した後は使えない） |
    ///
    /// **refresh_token が返らなければ、何もしない**（返すかは IdP の登録による。RFC 6749 §5.1 で任意）。
    /// </remarks>
    public class PublicClientTokens
    {
        /// <summary>公開クライアントの方式（秘密を空にして送る。#768）</summary>
        private const OAuth2AndOIDCEnum.AuthMethods PublicAuthMethod = OAuth2AndOIDCEnum.AuthMethods.client_secret_post;

        /// <summary>refresh_token が返っていれば、更新し、UserInfo を呼び、取り消す</summary>
        /// <param name="discovery">Discovery</param>
        /// <param name="client_id">client_id</param>
        /// <param name="token">トークン応答</param>
        /// <param name="sub">最初の id_token の sub（id_token が無ければ null。null なら sub を照合しない）</param>
        /// <returns>成功したら true（refresh_token が無ければ true）</returns>
        public static async Task<bool> RefreshAndRevokeAsync(Discovery discovery, string client_id, JObject token, string sub)
        {
            // **E2E が「refresh_token あり」の行で、更新・取り消しまで見る**（CliLoginE2E.ps1）
            string refreshToken = (string)token[OAuth2AndOIDCConst.RefreshToken];
            Console.WriteLine("     refresh_token " + (string.IsNullOrEmpty(refreshToken) ? "なし" : "あり"));
            if (string.IsNullOrEmpty(refreshToken))
            {
                return true;
            }

            // ---------------------------------------------------------------- 更新（RFC 6749 §6）
            JObject refreshed = await PublicClientTokens.RefreshAsync(discovery, client_id, refreshToken);
            if (refreshed == null || refreshed.ContainsKey(OAuth2AndOIDCConst.error))
            {
                Console.WriteLine("NG   refresh_token の更新が断られました"
                    + (refreshed == null ? "。" : " : " + DeviceFlow.ErrorOf(refreshed)));
                return false;
            }

            string accessToken = (string)refreshed[OAuth2AndOIDCConst.AccessToken];
            if (string.IsNullOrEmpty(accessToken))
            {
                Console.WriteLine("NG   更新の応答に access_token がありません。");
                return false;
            }

            string idToken = (string)refreshed[OAuth2AndOIDCConst.IDToken];
            if (!string.IsNullOrEmpty(idToken))
            {
                JObject claims = await IdTokenVerifier.VerifyAsync(
                    idToken, accessToken, null, discovery.Issuer, client_id, null);
                if (claims == null)
                {
                    return false;
                }
                if (sub != null && (string)claims[OAuth2AndOIDCConst.sub] != sub)
                {
                    Console.WriteLine("NG   更新で得た id_token の sub が、最初の id_token と違います。");
                    return false;
                }
            }

            // ---------------------------------------------------------------- UserInfo
            JObject userInfo = await PublicClientTokens.GetUserInfoAsync(discovery, accessToken);
            if (userInfo == null)
            {
                return false;
            }
            if (sub != null && (string)userInfo[OAuth2AndOIDCConst.sub] != sub)
            {
                Console.WriteLine("NG   更新した access_token の UserInfo の sub が、最初の id_token の sub と違います。");
                return false;
            }

            Console.WriteLine("OK   refresh_token で更新し、新しい access_token で UserInfo を得ました（id_token "
                + (string.IsNullOrEmpty(idToken) ? "なし" : "あり。検証した") + "）。");

            // ---------------------------------------------------------------- 取り消し（RFC 7009）
            //   **更新で新しい refresh_token が返れば、そちらを取り消す**（RFC 6749 §6 : 古いものは無効になることがある）
            string latest = (string)refreshed[OAuth2AndOIDCConst.RefreshToken];
            if (!string.IsNullOrEmpty(latest))
            {
                refreshToken = latest;
            }

            return await PublicClientTokens.RevokeAsync(discovery, client_id, refreshToken);
        }

        /// <summary>refresh_token で更新する（client_id だけを送る）</summary>
        /// <param name="discovery">Discovery</param>
        /// <param name="client_id">client_id</param>
        /// <param name="refreshToken">refresh_token</param>
        /// <returns>応答（JSON として読めなければ null）</returns>
        private static async Task<JObject> RefreshAsync(Discovery discovery, string client_id, string refreshToken)
        {
            string response = await OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                discovery.TokenEndpoint, client_id, "", null, refreshToken, PublicClientTokens.PublicAuthMethod, null);

            return PublicClientTokens.ParseOrNull(response);
        }

        /// <summary>UserInfo を引く</summary>
        /// <param name="discovery">Discovery</param>
        /// <param name="accessToken">access_token</param>
        /// <returns>UserInfo（断られたら null）</returns>
        private static async Task<JObject> GetUserInfoAsync(Discovery discovery, string accessToken)
        {
            JObject userInfo = PublicClientTokens.ParseOrNull(
                await OAuth2AndOIDCClient.GetUserInfoAsync(discovery.UserInfoEndpoint, accessToken));

            if (userInfo == null || userInfo.ContainsKey(OAuth2AndOIDCConst.error))
            {
                Console.WriteLine("NG   更新した access_token で、UserInfo が断られました"
                    + (userInfo == null ? "。" : " : " + DeviceFlow.ErrorOf(userInfo)));
                return null;
            }

            return userInfo;
        }

        /// <summary>refresh_token を取り消し、それで更新できなくなったかを見る</summary>
        /// <param name="discovery">Discovery</param>
        /// <param name="client_id">client_id</param>
        /// <param name="refreshToken">取り消す refresh_token</param>
        /// <returns>取り消せたら true</returns>
        /// <remarks>
        /// **成功は HTTP 200 だが、無効なトークンを送っても 200 が返る**（RFC 7009 §2.2）。失敗は error の JSON（§2.2.1）。
        /// 部品は本文だけを返すので、**本文が error を持たないことと、取り消した refresh_token で更新できなくなったこと**で判定する。
        /// </remarks>
        private static async Task<bool> RevokeAsync(Discovery discovery, string client_id, string refreshToken)
        {
            if (discovery.RevocationEndpoint == null)
            {
                // **取り消しの口は任意**（RFC 8414 §2 の revocation_endpoint は OPTIONAL）。広告が無ければ、取り消さない
                Console.WriteLine("     revocation_endpoint なし（取り消さない）");
                return true;
            }

            string response = await OAuth2AndOIDCClient.RevokeTokenAsync(
                discovery.RevocationEndpoint, client_id, "", null,
                refreshToken, OAuth2AndOIDCConst.RefreshToken, PublicClientTokens.PublicAuthMethod, null);

            if (!string.IsNullOrWhiteSpace(response))
            {
                JObject error = PublicClientTokens.ParseOrNull(response);
                if (error == null || error.ContainsKey(OAuth2AndOIDCConst.error))
                {
                    Console.WriteLine("NG   refresh_token の取り消しが断られました : "
                        + (error == null ? response : DeviceFlow.ErrorOf(error)));
                    return false;
                }
            }

            // **取り消した refresh_token では、もう更新できない**（RFC 7009 §2.1 : 取り消した後は使えない）
            //   **error を持つ JSON（RFC 6749 §5.2）だけを「更新できない」とする**（読めない応答は、障害と区別できない）
            JObject after = await PublicClientTokens.RefreshAsync(discovery, client_id, refreshToken);
            if (after == null)
            {
                Console.WriteLine("NG   取り消した refresh_token での更新の応答を、JSON として読めません。");
                return false;
            }
            if (!after.ContainsKey(OAuth2AndOIDCConst.error))
            {
                Console.WriteLine("NG   取り消した refresh_token で、まだ更新できます。");
                return false;
            }

            Console.WriteLine("OK   refresh_token を取り消し、取り消した refresh_token で更新できないことを確かめました（"
                + DeviceFlow.ErrorOf(after) + "）。");
            return true;
        }

        /// <summary>JSON を読む（読めなければ null）</summary>
        /// <param name="json">JSON</param>
        /// <returns>JObject</returns>
        private static JObject ParseOrNull(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                return JObject.Parse(json);
            }
            catch (JsonReaderException)
            {
                return null;
            }
        }
    }
}
