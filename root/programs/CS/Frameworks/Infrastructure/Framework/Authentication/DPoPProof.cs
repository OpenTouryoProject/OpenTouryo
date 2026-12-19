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
//* クラス名        ：DPoPProof
//* クラス日本語名  ：DPoP の証明（RFC 9449）を作る・検証する
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の A-2 / A-3）
//*  2026/10/22  玄人 幸道         htu の比較（IsSameHtu）を UriOperator から移した（DPoP 専用のため。private）。
//*                                クエリと素片を除くのは UriOperator.GetUrlWithoutQueryAndFragment で、作る側と共有する
//*  2026/10/22  玄人 幸道         Create の htu を http / https の絶対 URL に限った（それ以外は ArgumentException）
//*  2026/10/30  玄人 幸道         htu の比較を RFC 9449 4.3 どおりにした（末尾の "/"・パスの大文字小文字を区別する。
//*                                %エンコードを RFC 3986 6.2.2 で正規化し、net48 と net10.0 で結果を揃えた。#642）
//*  2026/11/05  玄人 幸道         iat を、小数の NumericDate でも受けるようにした（RFC 7519 2。#647。文字列は従来どおり断る）
//*  2026/12/02  玄人 幸道         htu の読み方が UriOperator.TryCreateAbsoluteUri に寄った（#728）。符号化していない空白・非 ASCII などを含む htu は、
//*                                Create では ArgumentException、Verify では false になったことを remarks に書いた（コードは変えていない）
//*  2026/12/07  玄人 幸道         Verify で、jwk の RSA の鍵が 2048 ビットより短ければ断るようにした（RFC 7518 3.3・3.5。#749）
//*  2026/12/13  玄人 幸道         jti を、綴りの違う CreateJitClaim ではなく CreateJtiClaim で作るようにした（#786）
//*  2026/12/15  玄人 幸道         Create で、signer の alg が非対称の署名でない・publicJwk の鍵の種類が合わない・
//*                                publicJwk が signer の鍵と組でないなら、ArgumentException にした（RFC 9449 4.2。#807）
//*  2026/12/19  玄人 幸道         Create で、signer の JWSHeader の typ・jwk を書き換えて戻すのをやめ、その呼び出しだけに渡す JWS.Create(payload, typ, cty, jwk) で作るようにした
//*                                （同じ signer を並行して使うと、ヘッダが dpop+jwt と jwk のまま戻らず、ほかの JWS に混ざっていた。#837）
//*  2026/12/19  玄人 幸道         signer はスレッドセーフでない前提を remarks に書き、「並行しても混ざらない」という書き方を改めた（#839）
//**********************************************************************************

using System;
using System.Text;
using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>DPoP の証明（RFC 9449）を作る・検証する</summary>
    /// <remarks>
    /// DPoP は「鍵を持っていること」を要求ごとに示させる仕組みである。
    /// 要求の DPoP ヘッダに、クライアントが自分の鍵で署名した短い JWT（証明）を添える。
    /// 公開鍵は、その JWT のヘッダ（jwk）に入っている。
    ///
    /// | 側 | 使う口 |
    /// |---|---|
    /// | クライアント | Create（OAuth2AndOIDCClient の DPoP の口も、これで証明を作る） |
    /// | 認可サーバ（/token） | Verify。返る jkt を、発行するトークンの cnf.jkt に書く |
    /// | リソース サーバ | VerifyForResource（Verify ＋ ath と cnf.jkt の照合） |
    ///
    /// **配備ごとに決めることは、ここに持ち込まない**（呼び出し側が持つ）。
    /// - jti の使い回しを拒む台帳（CreateProofId で鍵を作れる。RFC 9449 11.1）
    /// - nonce の作り方と有効期間（payload の nonce を、呼び出し側が照合する。RFC 9449 8 / 9）
    /// - htu の期待値の決め方（要求の Host ヘッダを信じず、設定から作るのが安全）
    /// - どの口で何を要求するか（cnf.jkt / dpop_jkt を見る経路）
    /// </remarks>
    public class DPoPProof
    {
        #region 定数

        /// <summary>iat が古すぎるとみなす既定の線</summary>
        /// <remarks>
        /// 証明は要求ごとに作るので、長く遡る必要は無い。狭すぎると時計のズレで落ちる。
        /// 使い回しはこの窓では止めない（jti の台帳と nonce で止める）。
        /// </remarks>
        public static readonly TimeSpan DefaultPastWindow = TimeSpan.FromMinutes(5);

        /// <summary>iat が未来すぎるとみなす既定の線（時計のズレの分だけ許す）</summary>
        public static readonly TimeSpan DefaultFutureWindow = TimeSpan.FromMinutes(1);

        #endregion

        #region クライアント側（A-2）：DPoP証明の作成

        /// <summary>DPoP証明（JWT）の生成（/token などへの要求用）</summary>
        /// <param name="signer">JWS（クライアントの秘密鍵。JwsFactory.CreateFromPrivateJwk など）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵。JwkOperator.ToPublic で作れる）</param>
        /// <param name="htm">string（要求の HTTP メソッド。例 : POST）</param>
        /// <param name="htu">string（要求の URL。クエリと素片は落として入れる）</param>
        /// <returns>証明（DPoP ヘッダの値）</returns>
        /// <remarks>
        /// 自由に利用できる。accessToken・nonce を入れない版（6 つの引数の版と同じ確かめをする）。
        /// **2026/12/15 から、signer の alg が非対称の署名でない・publicJwk が signer の鍵と組でないなどは ArgumentException**（RFC 9449 4.2。#807）。
        /// </remarks>
        /// <exception cref="ArgumentException">6 つの引数の版と同じ（htu が読めない、publicJwk に秘密鍵が入っている、signer・publicJwk が合わない）</exception>
        /// <exception cref="NotSupportedException">6 つの引数の版と同じ（signer が、利用者が JWS を直に派生し CreateWithHeaderJson を実装しないクラス）</exception>
        public static string Create(JWS signer, JObject publicJwk, string htm, string htu)
        {
            return DPoPProof.Create(signer, publicJwk, htm, htu, null, null);
        }

        /// <summary>DPoP証明（JWT）の生成</summary>
        /// <param name="signer">JWS（クライアントの秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="htm">string（要求の HTTP メソッド）</param>
        /// <param name="htu">string（要求の URL。クエリと素片は落として入れる）</param>
        /// <param name="accessToken">string（リソースへの要求なら access_token。ath を入れる。null なら入れない）</param>
        /// <param name="nonce">string（サーバが DPoP-Nonce で渡した値。null なら入れない）</param>
        /// <returns>証明（DPoP ヘッダの値）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// ヘッダ : typ=dpop+jwt、alg（signer が決める）、jwk（公開鍵）。
        /// ペイロード : jti、htm、htu、iat（数値）、ath（任意）、nonce（任意）。
        /// **signer の JWSHeader は書き換えない**（typ と jwk は JWS.Create(payload, typ, cty, jwk) で、その呼び出しだけに入れる）。
        /// **signer（JWS）はスレッドセーフでない**（JWS の remarks。#839）。並行して証明を作るなら、signer をスレッドごと（要求ごと）に作る
        /// （鍵は秘密鍵の JWK などで持ち、JwsFactory.CreateFromPrivateJwk で作る。同じ鍵なら、どの signer で作った証明も同じ jkt になる）。
        /// **2026/12/19 までは、signer の JWSHeader の typ / jwk を書き換えて戻していた**ので、同じ signer を並行して使うと、
        /// ヘッダが dpop+jwt と jwk のまま戻らず、ほかの JWS に混ざり、typ が JWT・jwk の無い証明ができることがあった（#837）。
        /// cty は出さない（signer の JWSHeader.cty も使わない）。kid・jku は signer の JWSHeader のとおり（従来と同じ）。
        /// **2026/12/19 から、signer が、利用者が JWS を直に派生したクラスで、CreateWithHeaderJson を実装していなければ NotSupportedException**
        /// （Create(string) だけを実装したクラスは、それまでは渡せた。部品の派生（JWS_RS*・JWS_PS*・JWS_ES*、JwsFactory が作るもの）は当たらない。人の判断。#837）。
        /// 証明は要求ごとに作ること（jti を使い回すと、サーバに断られる）。
        /// htu は、http / https の絶対 URL を UriOperator.GetUrlWithoutQueryAndFragment（TryCreateAbsoluteUri）で読む。
        /// **2026/12/02 から、スキーム・ホスト・ポート・パスに、符号化していない空白・非 ASCII・"|" などを含む htu は ArgumentException**
        /// （#728。RFC 3986 2：符号化して渡す）。捨てるクエリ・素片の中の文字では断らない。
        /// **2026/12/15 から、次は ArgumentException**（RFC 9449 4.2。#807。それまでは証明を作り、受ける側の Verify が断っていた）。
        /// - signer の alg が非対称の署名（RS*・PS*・ES*。JwsFactory.IsSupported）でない（HS* など MAC・none）
        /// - publicJwk の鍵の種類（kty。EC なら crv）が、signer の alg と合わない（JwsFactory.IsSameKeyType）
        /// - publicJwk が、signer の鍵と組でない（作った証明を publicJwk で検証し直して確かめる）。
        ///   RSA の鍵が 2048 ビットより短い publicJwk も当たる（JwsFactory.CreateFromJwk が null を返す。Verify も断る：#749）
        /// </remarks>
        /// <exception cref="ArgumentException">htu が読めない、publicJwk に秘密鍵が入っている、signer・publicJwk が上の条件に当たる</exception>
        /// <exception cref="NotSupportedException">signer が、利用者が JWS を直に派生し CreateWithHeaderJson を実装しないクラス（#837）</exception>
        public static string Create(JWS signer, JObject publicJwk,
            string htm, string htu, string accessToken, string nonce)
        {
            if (signer == null)
            {
                throw new ArgumentNullException(nameof(signer));
            }

            if (publicJwk == null)
            {
                throw new ArgumentNullException(nameof(publicJwk));
            }

            if (string.IsNullOrEmpty(htm))
            {
                throw new ArgumentNullException(nameof(htm));
            }

            // RFC 9449 4.2 : htu は HTTP の URI（クエリと素片を含まない）。
            string htuWithoutQuery = UriOperator.GetUrlWithoutQueryAndFragment(htu);

            if (string.IsNullOrEmpty(htuWithoutQuery))
            {
                throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(htu));
            }

            // RFC 9449 4.3 : jwk に秘密鍵が入っていてはならない。
            if (!JwkOperator.IsPublicOnly(publicJwk))
            {
                throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(publicJwk));
            }

            // RFC 9449 4.2 : alg は非対称の署名で、none・MAC であってはならない（#807）。
            string alg = signer.JWSHeader.alg;

            if (!JwsFactory.IsSupported(alg))
            {
                throw new ArgumentException(
                    "The alg of the signer must be an asymmetric digital signature algorithm (RFC 9449 4.2).", nameof(signer));
            }

            // jwk の鍵の種類が alg と合うこと（受ける側の Verify と同じ確かめ。#807）。
            if (!JwsFactory.IsSameKeyType(publicJwk, alg))
            {
                throw new ArgumentException("The publicJwk does not match the alg of the signer.", nameof(publicJwk));
            }

            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { OAuth2AndOIDCConst.jti, CmnJwtToken.CreateJtiClaim() },
                { OAuth2AndOIDCConst.htm, htm },
                { OAuth2AndOIDCConst.htu, htuWithoutQuery },
                // NumericDate（数値）で入れる（CmnJwtToken.CreateIatClaim は文字列を返すので使わない）。
                { OAuth2AndOIDCConst.iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds() }
            };

            if (!string.IsNullOrEmpty(accessToken))
            {
                payload.Add(OAuth2AndOIDCConst.ath, DPoPProof.CreateAth(accessToken));
            }

            if (!string.IsNullOrEmpty(nonce))
            {
                payload.Add(OAuth2AndOIDCConst.nonce, nonce);
            }

            // signer の JWSHeader は書き換えない（値がほかの呼び出しに残らないように。#837）。
            string proof = signer.Create(JsonConvert.SerializeObject(payload), JwtConst.DPOP_JWT, null, publicJwk);

            // publicJwk が signer の鍵と組であることを、作った証明を検証し直して確かめる（#807）。
            // 組でなければ、受ける側の Verify が署名の検証で断る証明になる。
            JWS verifier = JwsFactory.CreateFromJwk(alg, publicJwk);

            if (verifier == null || !verifier.Verify(proof))
            {
                throw new ArgumentException(
                    "The publicJwk is not the public key of the signer (or the RSA key is shorter than 2048 bits).", nameof(publicJwk));
            }

            return proof;
        }

        /// <summary>
        /// access_token のhash (ath) 計算（ath の値。RFC 9449 4.2）
        /// </summary>
        /// <param name="accessToken">string</param>
        /// <returns>BASE64URL(SHA-256(ASCII(access_token)))。空なら空文字</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static string CreateAth(string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                return "";
            }

            return CustomEncode.ToBase64UrlString(GetHash.GetHashBytes(
                CustomEncode.StringToByte(accessToken, CustomEncode.us_ascii), EnumHashAlgorithm.SHA256));
        }

        #endregion

        #region サーバ側（A-3）: DPoP証明の検証

        /// <summary>証明を検証し、鍵の指紋（jkt）を返す（既定の窓と alg）</summary>
        /// <param name="proof">string（DPoP ヘッダの値）</param>
        /// <param name="htm">string（この要求の HTTP メソッド）</param>
        /// <param name="htu">string（この口の URL）</param>
        /// <param name="jkt">out string（公開鍵の指紋。RFC 7638 の SHA-256）</param>
        /// <param name="payload">out JObject（証明のペイロード。nonce / jti の照合に使う）</param>
        /// <param name="errDescription">out string（断る理由。そのまま応答に載せられる英文）</param>
        /// <returns>使ってよければ true</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static bool Verify(string proof, string htm, string htu,
            out string jkt, out JObject payload, out string errDescription)
        {
            return DPoPProof.Verify(proof, htm, htu,
                DPoPProof.DefaultPastWindow, DPoPProof.DefaultFutureWindow, null,
                out jkt, out payload, out errDescription);
        }

        /// <summary>証明を検証し、鍵の指紋（jkt）を返す</summary>
        /// <param name="proof">string（DPoP ヘッダの値）</param>
        /// <param name="htm">string（この要求の HTTP メソッド）</param>
        /// <param name="htu">string（この口の URL。要求の Host ヘッダではなく、設定から作ること）</param>
        /// <param name="pastWindow">TimeSpan（iat をどこまで遡って受けるか）</param>
        /// <param name="futureWindow">TimeSpan（iat をどこまで先まで受けるか）</param>
        /// <param name="algs">string[]（受ける alg。null なら JwsFactory.SupportedAlgs）</param>
        /// <param name="jkt">out string（公開鍵の指紋。RFC 7638 の SHA-256）</param>
        /// <param name="payload">out JObject（証明のペイロード。nonce / jti の照合に使う）</param>
        /// <param name="errDescription">out string（断る理由。そのまま応答に載せられる英文）</param>
        /// <returns>使ってよければ true</returns>
        /// <remarks>
        /// 自由に利用できる。見るもの（RFC 9449 4.3）は次のとおり。
        ///
        /// | | |
        /// |---|---|
        /// | 形 | JWS（3 区切り）であること |
        /// | typ | dpop+jwt |
        /// | alg | algs に入っていること（none・共通鍵は入らない） |
        /// | jwk | 在ること。公開鍵だけであること。alg と鍵の種類が合っていること。RSA の鍵は 2048 ビット以上であること（RFC 7518 3.3・3.5。#749） |
        /// | 署名 | その jwk で検証できること |
        /// | jti | 在ること（使い回しの検出は、呼び出し側の台帳で行う） |
        /// | htm / htu | 期待どおりであること（htu はクエリと素片を除き、RFC 3986 の正規化の後に完全一致で比べる。末尾の "/"・パスの大文字小文字は区別する） |
        /// | iat | 数値で、窓の中であること |
        ///
        /// **nonce と jti の使い回しは見ない**（配備の決めである）。通った後で、
        /// payload の nonce を照合し、CreateProofId(jkt, jti) で台帳に記録すること。
        /// **台帳への記録は、検証に通った後で行う**（壊した証明を投げるだけで、相手の jti を焼かせないため）。
        ///
        /// 外から来る値なので、読めなくても例外にせず false を返す。
        /// error の値は口によって違う（/token は invalid_dpop_proof、リソースは invalid_token）ので、
        /// 呼び出し側が決める。
        /// </remarks>
        public static bool Verify(string proof, string htm, string htu,
            TimeSpan pastWindow, TimeSpan futureWindow, string[] algs,
            out string jkt, out JObject payload, out string errDescription)
        {
            jkt = "";
            payload = null;
            errDescription = "";

            try
            {
                JObject header = JwtReader.TryReadHeader(proof);
                JObject body = JwtReader.TryReadPayload(proof);

                if (header == null || body == null)
                {
                    errDescription = "The DPoP proof is not a JWS.";
                    return false;
                }

                // typ（署名の検証でも確かめるが、先に読んで分かる誤りは分けて返す）
                if (JwtReader.TryReadTyp(proof) != JwtConst.DPOP_JWT)
                {
                    errDescription = "The DPoP proof must have typ=" + JwtConst.DPOP_JWT + ".";
                    return false;
                }

                // alg（非対称の、受けると決めたものだけ）
                string alg = JwtReader.TryReadAlg(proof);

                if (!JwsFactory.IsSupported(alg)
                    || (algs != null && Array.IndexOf(algs, alg) < 0))
                {
                    errDescription = "The DPoP proof is signed with an unsupported alg.";
                    return false;
                }

                // jwk（公開鍵だけ。alg と鍵の種類が合っていること）
                JObject jwk = header[JwtConst.jwk] as JObject;

                if (jwk == null)
                {
                    errDescription = "The DPoP proof must have a jwk header.";
                    return false;
                }

                if (!JwkOperator.IsPublicOnly(jwk))
                {
                    errDescription = "The jwk of the DPoP proof must not contain a private key.";
                    return false;
                }

                if (!JwsFactory.IsSameKeyType(jwk, alg))
                {
                    errDescription = "The jwk of the DPoP proof does not match the alg.";
                    return false;
                }

                // RSA の鍵は 2048 ビット以上（RFC 7518 3.3・3.5。鍵を選ぶのはクライアントなので、ここで見る。#749）
                if (!JwsFactory.HasAcceptableKeyLength(jwk))
                {
                    errDescription = "The RSA key in the jwk of the DPoP proof must be "
                        + JwsFactory.MinRsaKeyBits + " bits or larger.";
                    return false;
                }

                // 署名（鍵は要求の中に在る）
                JWS jws = JwsFactory.CreateFromJwk(alg, jwk);

                if (jws == null || !jws.Verify(proof, JwtConst.DPOP_JWT))
                {
                    errDescription = "The signature of the DPoP proof is invalid.";
                    return false;
                }

                // jti（在ること）
                if (string.IsNullOrEmpty(DPoPProof.GetString(body, OAuth2AndOIDCConst.jti)))
                {
                    errDescription = "The DPoP proof must have a jti.";
                    return false;
                }

                // htm / htu
                if (!string.Equals(DPoPProof.GetString(body, OAuth2AndOIDCConst.htm), htm, StringComparison.Ordinal))
                {
                    errDescription = "The htm of the DPoP proof does not match the request.";
                    return false;
                }

                if (!DPoPProof.IsSameHtu(DPoPProof.GetString(body, OAuth2AndOIDCConst.htu), htu))
                {
                    errDescription = "The htu of the DPoP proof does not match the request.";
                    return false;
                }

                // iat（窓の中）
                if (!DPoPProof.IsFreshIat(body[OAuth2AndOIDCConst.iat], pastWindow, futureWindow))
                {
                    errDescription = "The iat of the DPoP proof is not acceptable.";
                    return false;
                }

                jkt = JwkOperator.Thumbprint(jwk);

                if (string.IsNullOrEmpty(jkt))
                {
                    errDescription = "The jwk of the DPoP proof could not be read.";
                    return false;
                }

                payload = body;
                return true;
            }
            catch (Exception)
            {
                // 外から来る値なので、例外にしない。
                jkt = "";
                payload = null;
                errDescription = "The DPoP proof could not be verified.";
                return false;
            }
        }

        /// <summary>Resource Serverで、証明とトークンの結び付きを照合（既定の窓と alg）</summary>
        /// <param name="proof">string（DPoP ヘッダの値）</param>
        /// <param name="htm">string（この要求の HTTP メソッド）</param>
        /// <param name="htu">string（この口の URL）</param>
        /// <param name="accessToken">string（提示された access_token）</param>
        /// <param name="boundJkt">string（トークンの cnf.jkt）</param>
        /// <param name="payload">out JObject（証明のペイロード）</param>
        /// <param name="errDescription">out string（断る理由）</param>
        /// <returns>使ってよければ true</returns>
        /// <remarks>
        /// 自由に利用できる。Verify に、次の 2 つを足す（RFC 9449 7.1）。
        /// - ath が、提示された access_token の指紋と一致すること（別のトークンに付けた証明を使い回させない）
        /// - 証明の鍵が、トークンの cnf.jkt と同じであること（持ち主であることの確認）
        /// Authorization のスキームが DPoP であることは、呼び出し側が確かめること（AuthenticationHeader.GetAccessToken）。
        /// </remarks>
        public static bool VerifyForResource(string proof, string htm, string htu,
            string accessToken, string boundJkt, out JObject payload, out string errDescription)
        {
            payload = null;

            if (string.IsNullOrEmpty(proof))
            {
                errDescription = "A DPoP proof is required for this access token.";
                return false;
            }

            if (!DPoPProof.Verify(proof, htm, htu, out string jkt, out JObject body, out errDescription))
            {
                return false;
            }

            if (string.IsNullOrEmpty(boundJkt) || !string.Equals(jkt, boundJkt, StringComparison.Ordinal))
            {
                errDescription = "The DPoP proof was signed with another key.";
                return false;
            }

            string ath = DPoPProof.GetString(body, OAuth2AndOIDCConst.ath);

            if (string.IsNullOrEmpty(ath)
                || !string.Equals(ath, DPoPProof.CreateAth(accessToken), StringComparison.Ordinal))
            {
                errDescription = "The ath of the DPoP proof does not match the access token.";
                return false;
            }

            payload = body;
            return true;
        }

        /// <summary>使い回しを拒む台帳に記録する鍵</summary>
        /// <param name="jkt">string（鍵の指紋）</param>
        /// <param name="jti">string（証明の jti）</param>
        /// <returns>BASE64URL(SHA-256(UTF-8(jkt + "." + jti)))。どちらかが空なら空文字</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// - jti だけを鍵にしない。jti はクライアントが決めるので、他の相手の値を先に使って塞げてしまう。
        ///   jkt と組にすれば、台帳は「鍵ごと」になる（RFC 9449 11.1）
        /// - 区切りに "." を入れる（境目の違う 2 つの組が、同じ値にならないため）
        /// - UTF-8 で読む（jti は ASCII の外の文字を含みうる。ASCII で読むと違う jti が同じ値に潰れる）
        /// - 指紋にするので、jti の長さに依らず一定の長さになり、jkt もそのまま残らない
        /// 台帳は、DefaultPastWindow ＋ DefaultFutureWindow（使った窓の和）の間だけ持てばよい。
        /// </remarks>
        public static string CreateProofId(string jkt, string jti)
        {
            if (string.IsNullOrEmpty(jkt) || string.IsNullOrEmpty(jti))
            {
                return "";
            }

            return CustomEncode.ToBase64UrlString(GetHash.GetHashBytes(
                CustomEncode.StringToByte(jkt + "." + jti, CustomEncode.UTF_8), EnumHashAlgorithm.SHA256));
        }

        #endregion

        #region private

        /// <summary>DPoP の証明の htu が、要求の URL と同じか（RFC 9449 4.3）</summary>
        /// <param name="actual">string（DPoP の証明の htu）</param>
        /// <param name="expected">string（要求を受けた口の URL）</param>
        /// <returns>同じなら true（どちらかが絶対 URL でなければ false）</returns>
        /// <remarks>
        /// クエリ（?）と素片（#）を落とし（RFC 9449 4.3 の 9）、RFC 3986 の正規化をしてから、完全一致で比べる。
        ///
        /// - スキーム・ホストの大文字小文字、既定のポート、空のパス（"/"）、ドット セグメント
        ///   （RFC 3986 6.2.2.1・6.2.2.3・6.2.3。Uri の正規化に従う）
        /// - %エンコードの 16 進を大文字にし、予約外文字（英数字と "-" "." "_" "~"）は戻す（RFC 3986 6.2.2.1・6.2.2.2）。
        ///   Uri は、net10.0 では予約外文字を戻すが net48 では戻さないので、ここで揃える
        /// - **末尾の "/" と、パスの大文字小文字は区別する**（別の URI である）
        ///
        /// 2026/10/30 まで、末尾の "/" を落とし、パスの大文字小文字も区別せずに比べていた（#642）。
        ///
        /// **2026/12/02 から、スキーム・ホスト・ポート・パスに、符号化していない空白・非 ASCII・"|" などを含む URL は、どちら側でも false**
        /// （UriOperator.TryCreateAbsoluteUri で読む。#728）。要求の URL は、復号していない（符号化したままの）値を渡すこと。
        /// </remarks>
        private static bool IsSameHtu(string actual, string expected)
        {
            string a = UriOperator.GetUrlWithoutQueryAndFragment(actual);
            string b = UriOperator.GetUrlWithoutQueryAndFragment(expected);

            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }

            return string.Equals(
                DPoPProof.NormalizePercentEncoding(a),
                DPoPProof.NormalizePercentEncoding(b),
                StringComparison.Ordinal);
        }

        /// <summary>%エンコードを正規化する（RFC 3986 6.2.2.1・6.2.2.2）</summary>
        /// <param name="url">string（Uri で正規化した URL）</param>
        /// <returns>16 進を大文字にし、予約外文字の %エンコードを戻した URL</returns>
        private static string NormalizePercentEncoding(string url)
        {
            StringBuilder sb = new StringBuilder(url.Length);

            for (int i = 0; i < url.Length; i++)
            {
                if (url[i] == '%' && i + 2 < url.Length
                    && Uri.IsHexDigit(url[i + 1]) && Uri.IsHexDigit(url[i + 2]))
                {
                    char c = (char)Convert.ToInt32(url.Substring(i + 1, 2), 16);

                    // 予約外文字（RFC 3986 2.3）
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                        || c == '-' || c == '.' || c == '_' || c == '~')
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        sb.Append('%')
                            .Append(char.ToUpperInvariant(url[i + 1]))
                            .Append(char.ToUpperInvariant(url[i + 2]));
                    }

                    i += 2;
                }
                else
                {
                    sb.Append(url[i]);
                }
            }

            return sb.ToString();
        }

        /// <summary>iat が窓の中か</summary>
        /// <param name="iat">JToken（NumericDate）</param>
        /// <param name="pastWindow">TimeSpan</param>
        /// <param name="futureWindow">TimeSpan</param>
        /// <returns>窓の中なら true</returns>
        /// <remarks>
        /// **数値でなければ受けない**（RFC 7519 2 の NumericDate。文字列は断る）。
        /// **小数も受ける**（NumericDate は整数でない値も表せる。RFC 9449 4.2 の iat も NumericDate。#647）。
        /// 2026/11/05 までは、整数でなければ断っていた。
        /// </remarks>
        private static bool IsFreshIat(JToken iat, TimeSpan pastWindow, TimeSpan futureWindow)
        {
            decimal issued;
            if (!CmnJwtToken.TryReadNumericDate(iat, false, out issued))
            {
                return false;
            }

            // 窓の端は、いまの時刻（ミリ秒まで）から作り、秒の小数で比べる
            decimal now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000m;

            return (now - (decimal)pastWindow.TotalSeconds) <= issued && issued <= (now + (decimal)futureWindow.TotalSeconds);
        }

        /// <summary>文字列の項目を読む（文字列でなければ null）</summary>
        /// <param name="obj">JObject</param>
        /// <param name="name">string</param>
        /// <returns>値</returns>
        private static string GetString(JObject obj, string name)
        {
            JToken token = obj[name];
            return (token != null && token.Type == JTokenType.String) ? (string)token : null;
        }

        #endregion
    }
}
