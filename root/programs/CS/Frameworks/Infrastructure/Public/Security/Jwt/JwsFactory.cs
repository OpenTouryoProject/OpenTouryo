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
//* クラス名        ：JwsFactory
//* クラス日本語名  ：alg から JWS（署名・検証器）を作る
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の D / G-8）
//*  2026/12/07  玄人 幸道         RSA の鍵の長さ（2048 ビット以上）を見る HasAcceptableKeyLength・MinRsaKeyBits を追加（RFC 7518 3.3・3.5。#749）
//*  2026/12/07  玄人 幸道         RSAParameters を受ける HasAcceptableKeyLength を追加（#754）
//*  2026/12/15  玄人 幸道         HMAC の鍵の最小の長さ GetMinHmacKeyBytes と、JWS・JWE が鍵を受け取ったときに長さを確かめる RequireAcceptableKeyLength を追加（RFC 7518 3.2・3.3・3.5・4.2・4.3。#816）
//*  2026/12/15  玄人 幸道         JWK の alg と、渡された alg を照合する HasMatchingJwkAlg と、CreateFromJwk でそれを行うかの MatchJwkAlg（既定 false）を追加（RFC 8725 3.1。#819）
//*  2026/12/31  玄人 幸道         JWK の use・key_ops が署名の検証を表すかを見る IsUsableForVerify を追加し、CreateFromJwk で確かめるようにした（RFC 7517 4.2・4.3。#884）
//*  2026/12/31  玄人 幸道         ROCA（CVE-2017-15361）の弱い RSA 鍵を見分ける IsRocaVulnerable を追加し、HasAcceptableKeyLength・RequireAcceptableKeyLength で断るようにした（#885）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>alg から JWS（署名・検証器）を作る</summary>
    /// <remarks>
    /// JWS は alg ごとに型が分かれている（JWS_RS256 〜 JWS_ES512）ので、
    /// ヘッダの alg の文字列から 1 本で引く口が無かった（#634）。
    /// **alg と型の対応は、ここだけが持つ。**
    ///
    /// 扱うのは非対称鍵の alg（RS* / PS* / ES*）だけである。
    /// HS*（共通鍵）と none は扱わない（相手の公開鍵で検証する場面のための部品であるため）。
    ///
    /// | alg | kty | crv |
    /// |---|---|---|
    /// | RS256 / RS384 / RS512 / PS256 / PS384 / PS512 | RSA | （無し。1 本の鍵で 6 つ） |
    /// | ES256 | EC | P-256 |
    /// | ES384 | EC | P-384 |
    /// | ES512 | EC | P-521 |
    /// </remarks>
    public class JwsFactory
    {
        #region 表

        /// <summary>扱う alg（並びは広告にもそのまま使える）</summary>
        private static readonly string[] _supportedAlgs = new string[]
        {
            JwtConst.RS256, JwtConst.RS384, JwtConst.RS512,
            JwtConst.PS256, JwtConst.PS384, JwtConst.PS512,
            JwtConst.ES256, JwtConst.ES384, JwtConst.ES512
        };

        /// <summary>扱う alg の一覧</summary>
        /// <remarks>
        /// 自由に利用できる。
        /// 毎回、新しい配列を返す（呼び出し側が書き換えても表は変わらない）。
        /// </remarks>
        public static string[] SupportedAlgs
        {
            get { return (string[])JwsFactory._supportedAlgs.Clone(); }
        }

        /// <summary>扱う alg か</summary>
        /// <param name="alg">alg</param>
        /// <returns>扱うなら true</returns>
        /// <remarks>自由に利用できる。大文字小文字を区別する（RFC 7515 4.1.1）。</remarks>
        public static bool IsSupported(string alg)
        {
            return !string.IsNullOrEmpty(alg)
                && Array.IndexOf(JwsFactory._supportedAlgs, alg) >= 0;
        }

        /// <summary>alg が要る kty</summary>
        /// <param name="alg">alg</param>
        /// <returns>RSA / EC（扱わない alg なら null）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static string GetKty(string alg)
        {
            if (!JwsFactory.IsSupported(alg))
            {
                return null;
            }

            return (JwsFactory.GetCrv(alg) != null) ? JwtConst.EC : JwtConst.RSA;
        }

        /// <summary>alg が要る crv</summary>
        /// <param name="alg">alg</param>
        /// <returns>P-256 / P-384 / P-521（RSA と扱わない alg なら null）</returns>
        /// <remarks>自由に利用できる。EC は alg と曲線が対応する（RFC 7518 3.4）。</remarks>
        public static string GetCrv(string alg)
        {
            if (alg == JwtConst.ES256) { return JwtConst.P256; }
            if (alg == JwtConst.ES384) { return JwtConst.P384; }
            if (alg == JwtConst.ES512) { return JwtConst.P521; }

            return null;
        }

        /// <summary>JWK の鍵が、alg に合っているか</summary>
        /// <param name="jwk">JWK</param>
        /// <param name="alg">ヘッダの alg</param>
        /// <returns>合っていれば true</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **アルゴリズムの取り違えを防ぐ。** 鍵の材料を検証器に渡す前に確かめる。
        /// EC は crv まで見る。kty だけでは、P-256 の鍵で ES512 を名乗る JWS を通してしまう。
        /// JWK の alg（RFC 7517 4.4。任意）とは照合しない（RSA の 1 本の鍵を RS* / PS* で共有する発行者がいるため）。
        /// JWK の alg との照合は HasMatchingJwkAlg で、CreateFromJwk は MatchJwkAlg が true のときに行う（#819）。
        /// </remarks>
        public static bool IsSameKeyType(JObject jwk, string alg)
        {
            string kty = JwsFactory.GetKty(alg);

            if (jwk == null || kty == null)
            {
                return false;
            }

            if (JwsFactory.GetString(jwk, JwtConst.kty) != kty)
            {
                return false;
            }

            string crv = JwsFactory.GetCrv(alg);
            return crv == null || JwsFactory.GetString(jwk, JwtConst.crv) == crv;
        }

        /// <summary>use と矛盾する key_ops の値（暗号化・鍵の包み・鍵の導出。RFC 7517 4.2・4.3）</summary>
        private static readonly string[] EncryptionKeyOps = new string[]
        {
            "encrypt", "decrypt", "wrapKey", "unwrapKey", "deriveKey", "deriveBits"
        };

        /// <summary>JWK の use・key_ops が、署名の検証に使ってよいことを表すか</summary>
        /// <param name="jwk">JWK</param>
        /// <returns>使ってよければ true（jwk が null なら false）</returns>
        /// <remarks>
        /// 自由に利用できる。CreateFromJwk が確かめる（#884）。
        /// - **use が在れば sig**（RFC 7517 4.2。大文字小文字を区別する。enc・ほかの値は署名に使わない）
        /// - **key_ops が在れば、文字列の配列で、値が重ならず、verify を含む**（RFC 7517 4.3。重なりは MUST NOT）
        /// - **use と key_ops が両方在れば、key_ops に暗号化の値（encrypt など）を含まない**（4.3：両方使うなら、意味を合わせる MUST）
        /// どちらも無ければ true（どちらも任意。RFC 7517 4.2・4.3）。
        /// </remarks>
        public static bool IsUsableForVerify(JObject jwk)
        {
            if (jwk == null)
            {
                return false;
            }

            JToken use = jwk[JwtConst.use];
            if (use != null && !(use.Type == JTokenType.String && (string)use == JwtConst.use_sig))
            {
                return false;
            }

            JToken token = jwk[JwtConst.key_ops];
            if (token == null)
            {
                return true;
            }

            JArray ops = token as JArray;
            if (ops == null)
            {
                return false;
            }

            HashSet<string> values = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken op in ops)
            {
                if (op.Type != JTokenType.String || !values.Add((string)op))
                {
                    return false;
                }
            }

            if (use != null && JwsFactory.EncryptionKeyOps.Any(x => values.Contains(x)))
            {
                return false;
            }

            return values.Contains(JwtConst.key_ops_verify);
        }

        /// <summary>JWK の alg との照合を、CreateFromJwk で行うか</summary>
        private static volatile bool _matchJwkAlg = false;

        /// <summary>CreateFromJwk で、JWK の alg と、渡された alg を照合するか（既定 false。#819）</summary>
        /// <remarks>
        /// 自由に利用できる。**プロセス全体に効く。**
        /// true にすると、**JWK に alg が在り、渡された alg と違えば、CreateFromJwk は null を返す**（HasMatchingJwkAlg）。
        /// alg の無い JWK は、true でも従来どおり通す（RFC 7517 4.4 の alg は任意）。
        ///
        /// RFC 8725 3.1 は、1 つの鍵を 1 つの alg だけで使うことを求める。照合すれば、相手の JWK Set に載った alg の
        /// ほかの alg（同じ RSA の鍵の PS256 と RS256 など）で署名した JWS を受けない。
        ///
        /// **既定を false にしているのは、相互運用のため。** 1 本の RSA の鍵を RS256〜PS512 で使い、JWK Set には
        /// 1 つの alg（RS256）で載せる発行者がいる（汎用認証サイトも、1 本の RSA の鍵を RS256〜PS512 の署名に使い、JWK Set には RS256 で載せている）。
        /// true にすると、その発行者の RS256 以外の署名を、kid で引いた JWK では検証できなくなる。
        /// 相手の JWK Set が alg ごとに鍵を分けて載せているなら、true にする。
        /// </remarks>
        public static bool MatchJwkAlg
        {
            get { return JwsFactory._matchJwkAlg; }
            set { JwsFactory._matchJwkAlg = value; }
        }

        /// <summary>JWK の alg が、渡された alg と矛盾しないか</summary>
        /// <param name="jwk">JWK</param>
        /// <param name="alg">ヘッダの alg</param>
        /// <returns>JWK に alg が無いか、在って alg と同じなら true（jwk が null・alg が文字列でなければ false）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **1 つの鍵を、JWK に書かれた alg のほかで使わせない**（RFC 8725 3.1。RFC 7517 4.4 の alg）。
        /// 大文字小文字を区別する（RFC 7515 4.1.1）。MatchJwkAlg の値は見ない（呼び出し側が決める）。
        /// </remarks>
        public static bool HasMatchingJwkAlg(JObject jwk, string alg)
        {
            if (jwk == null)
            {
                return false;
            }

            JToken token = jwk[JwtConst.alg];
            if (token == null)
            {
                return true;
            }

            return token.Type == JTokenType.String && (string)token == alg;
        }

        /// <summary>RSA の鍵に求める最小のビット数</summary>
        /// <remarks>
        /// 自由に利用できる。
        /// RFC 7518 3.3（RS256 など）・3.5（PS256 など）：「A key of size 2048 bits or larger MUST be used with these algorithms.」
        /// </remarks>
        public const int MinRsaKeyBits = 2048;

        /// <summary>JWK の鍵が、alg に求められる長さを満たすか</summary>
        /// <param name="jwk">JWK</param>
        /// <returns>満たせば true（RSA 以外の鍵は true。RSA で n が読めなければ false）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **RSA の鍵は、法（n）が MinRsaKeyBits（2048）ビット以上であること**（RFC 7518 3.3・3.5）。
        /// 鍵を選ぶのが相手（DPoP の証明を作るクライアントなど）のとき、検証の前に確かめる（#749）。
        /// EC の鍵は見ない（曲線が長さを決め、IsSameKeyType が alg と crv の対応を見る）。
        /// **alg は受けない。alg と鍵の種類の照合（IsSameKeyType）を、先に行うこと**
        /// （kty が RSA でない・無い鍵は true になるので、これだけでは「RS* に使ってよい鍵」とは言えない）。
        /// 外から来る値を扱うため、読めなくても例外にせず false を返す。
        /// **ROCA（CVE-2017-15361）の弱い RSA 鍵も false**（IsRocaVulnerable。長さが足りても、公開鍵から秘密鍵を求められる。#885）。
        /// 2026/12/31 までは、ROCA の鍵でも長さが足りれば true を返していた。
        /// </remarks>
        public static bool HasAcceptableKeyLength(JObject jwk)
        {
            if (jwk == null)
            {
                return false;
            }

            if (JwsFactory.GetString(jwk, JwtConst.kty) != JwtConst.RSA)
            {
                return true;
            }

            string n = JwsFactory.GetString(jwk, JwtConst.n);

            if (string.IsNullOrEmpty(n))
            {
                return false;
            }

            byte[] modulus;

            try
            {
                modulus = CustomEncode.FromBase64UrlString(n);
            }
            catch (Exception)
            {
                // BASE64URL でない（外から来た値なので、例外にしない）。
                return false;
            }

            return JwsFactory.GetBitLength(modulus) >= JwsFactory.MinRsaKeyBits
                && !JwsFactory.IsRocaVulnerable(modulus);
        }

        /// <summary>HMAC の鍵に求める最小のバイト数</summary>
        /// <param name="alg">alg（HS256・HS384・HS512）</param>
        /// <returns>ハッシュの出力の長さ（HS256 は 32・HS384 は 48・HS512 は 64）。HMAC でない alg は 0</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **HMAC でない alg（RS256 など）は 0 を返す。** 鍵の長さの確かめに使うなら、alg が HS* であることを先に確かめる。
        /// RFC 7518 3.2：「A key of the same size as the hash output (for instance, 256 bits for "HS256") or larger MUST be used with this algorithm.」
        /// </remarks>
        public static int GetMinHmacKeyBytes(string alg)
        {
            switch (alg)
            {
                case JwtConst.HS256: return 32;
                case JwtConst.HS384: return 48;
                case JwtConst.HS512: return 64;
                default: return 0;
            }
        }

        /// <summary>HMAC の鍵が、alg に求められる長さを満たすことを確かめる（満たさなければ例外）</summary>
        /// <param name="alg">alg（HS256・HS384・HS512）</param>
        /// <param name="key">鍵</param>
        /// <param name="paramName">例外に書く引数名</param>
        /// <remarks>
        /// JWS_HMACSHA が、鍵を受け取ったときに使う（#816。RFC 7518 3.2）。
        /// 鍵は利用者のアプリが持つもの（設定の共通鍵など）なので、誤った設定に、作った時点で気付けるよう例外にする。
        /// </remarks>
        internal static void RequireAcceptableKeyLength(string alg, byte[] key, string paramName)
        {
            int min = JwsFactory.GetMinHmacKeyBytes(alg);

            if (key == null || key.Length < min)
            {
                throw new ArgumentException(
                    "The key of " + alg + " must be " + min + " bytes or longer (RFC 7518 3.2).", paramName);
            }
        }

        /// <summary>RSA の鍵が、求められる長さ（MinRsaKeyBits）を満たすことを確かめる（満たさなければ例外）</summary>
        /// <param name="aa">AsymmetricAlgorithm（RSA でなければ見ない）</param>
        /// <param name="paramName">例外に書く引数名</param>
        /// <remarks>
        /// RSA の JWS（RS*・PS*）・JWE（RSA1_5・RSA-OAEP）が、鍵を受け取ったときに使う（#816。RFC 7518 3.3・3.5・4.2・4.3）。
        /// 数え方は HasAcceptableKeyLength(RSAParameters) と同じ（法のビット数。先頭の 0 のバイトは数えない）。
        /// RSA でない鍵（EC・DSA）は見ない（EC は、曲線が alg に合うことを IsSameKeyType が確かめる）。
        /// **ROCA（CVE-2017-15361）の弱い RSA 鍵も例外にする**（IsRocaVulnerable。その鍵の署名は、誰でも偽造できる。#885）。
        /// </remarks>
        internal static void RequireAcceptableKeyLength(AsymmetricAlgorithm aa, string paramName)
        {
            RSA rsa = aa as RSA;

            if (rsa == null)
            {
                return;
            }

            RSAParameters param = rsa.ExportParameters(false);

            if (param.Modulus == null || JwsFactory.GetBitLength(param.Modulus) < JwsFactory.MinRsaKeyBits)
            {
                throw new ArgumentException(
                    "The RSA key must be " + JwsFactory.MinRsaKeyBits + " bits or longer (RFC 7518 3.3, 3.5, 4.2, 4.3).", paramName);
            }

            if (JwsFactory.IsRocaVulnerable(param.Modulus))
            {
                throw new ArgumentException(
                    "The RSA key has the ROCA fingerprint (CVE-2017-15361). Generate a new key.", paramName);
            }
        }

        /// <summary>RSA の鍵のパラメタが、求められる長さを満たすか</summary>
        /// <param name="param">RSAParameters（公開鍵でも秘密鍵でもよい）</param>
        /// <returns>法（Modulus）が MinRsaKeyBits（2048）ビット以上なら true（Modulus が無ければ false）</returns>
        /// <remarks>
        /// 自由に利用できる。JWK を受ける版と同じ数え方である（先頭の 0 のバイトは数えない。RFC 7518 3.3・3.5）。
        /// JwtAssertion・RequestObject の RSAParameters を受ける検証の版が使う（#754）。
        /// **ROCA（CVE-2017-15361）の弱い RSA 鍵も false**（IsRocaVulnerable。#885）。2026/12/31 までは、長さだけを見ていた。
        /// </remarks>
        public static bool HasAcceptableKeyLength(RSAParameters param)
        {
            return param.Modulus != null
                && JwsFactory.GetBitLength(param.Modulus) >= JwsFactory.MinRsaKeyBits
                && !JwsFactory.IsRocaVulnerable(param.Modulus);
        }

        /// <summary>ROCA の見分けに使う小さな素数（3 から 167 まで）</summary>
        private static readonly int[] RocaPrimes =
        {
            3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89, 97,
            101, 103, 107, 109, 113, 127, 131, 137, 139, 149, 151, 157, 163, 167
        };

        /// <summary>素数ごとの、65537 の冪の余りの集合（RocaPrimes と同じ順）</summary>
        private static readonly bool[][] RocaSubgroups = JwsFactory.CreateRocaSubgroups();

        /// <summary>RocaSubgroups を作る（素数 p ごとに、65537^k mod p の値に印を付ける）</summary>
        /// <returns>素数ごとの、余りの集合</returns>
        private static bool[][] CreateRocaSubgroups()
        {
            bool[][] ret = new bool[JwsFactory.RocaPrimes.Length][];

            for (int i = 0; i < JwsFactory.RocaPrimes.Length; i++)
            {
                int p = JwsFactory.RocaPrimes[i];
                bool[] set = new bool[p];
                int x = 1;

                while (!set[x])
                {
                    set[x] = true;
                    x = (int)((long)x * 65537 % p);
                }

                ret[i] = set;
            }

            return ret;
        }

        /// <summary>RSA の鍵の法が、ROCA（CVE-2017-15361）の弱い鍵の形か</summary>
        /// <param name="modulus">法（n。符号なし・ビッグ エンディアン。JWK の n・RSAParameters.Modulus）</param>
        /// <returns>ROCA の弱い鍵の形なら true（null・空なら false）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// ROCA の鍵（Infineon の RSALib が作った鍵）は、素数が p = k * M + (65537^a mod M) の形をしており、公開鍵から秘密鍵を求められる。
        /// その法は、小さな素数（3〜167）で割った余りが、どれも 65537 の冪のどれかに一致する。
        /// ここでは、発見者の検出器（crocs-muni/roca の detect.py の has_fingerprint_moduli）と同じ見分け方をする
        /// （素数の一覧は同じ。余りの集合は、検出器の定数を写さず、65537 の冪から作る）。
        /// 正しく作った鍵が当たる確率は、各素数で余りの集合に入る割合の積で、きわめて小さい。
        /// HasAcceptableKeyLength・RequireAcceptableKeyLength が使う（#885）。
        /// </remarks>
        public static bool IsRocaVulnerable(byte[] modulus)
        {
            if (modulus == null || modulus.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < JwsFactory.RocaPrimes.Length; i++)
            {
                int p = JwsFactory.RocaPrimes[i];
                int r = 0;

                foreach (byte b in modulus)
                {
                    r = (r * 256 + b) % p;
                }

                if (!JwsFactory.RocaSubgroups[i][r])
                {
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region 検証器（公開鍵）

        /// <summary>JWK（公開鍵）から、検証する JWS を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="jwk">JWK（公開鍵）</param>
        /// <returns>JWS（扱わない alg・鍵が合わない・読めない場合は null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// jwks_uri から kid で引いた鍵や、DPoP の証明のヘッダの jwk を検証に使う経路である。
        /// IsSameKeyType で鍵と alg の対応を確かめてから作る。
        /// **MatchJwkAlg が true なら、JWK の alg が渡された alg と違うときも null**（HasMatchingJwkAlg。RFC 8725 3.1。#819）。
        /// **use が sig でない・key_ops に verify が無い JWK も null**（IsUsableForVerify。RFC 7517 4.2・4.3。#884）。
        /// 2026/12/31 までは、use・key_ops を見ず、暗号化用の鍵（use が enc など）でも検証器を返していた。
        /// 外から来る値を扱うため、読めなければ例外にせず null を返す。
        /// **RSA の鍵が 2048 ビットより短くても null**（検証器が、作るときに断るため。RFC 7518 3.3・3.5。#816）。
        /// 2026/12/15 までは、短い鍵でも検証器を返していた（Framework の検証の口は、先に HasAcceptableKeyLength で断っていた）。
        /// </remarks>
        public static JWS CreateFromJwk(string alg, JObject jwk)
        {
            if (!JwsFactory.IsSameKeyType(jwk, alg))
            {
                return null;
            }

            // **use・key_ops が署名の検証を表す**（無ければ受ける。RFC 7517 4.2・4.3。#884）
            if (!JwsFactory.IsUsableForVerify(jwk))
            {
                return null;
            }

            // **1 つの鍵を 1 つの alg で**（設定したときだけ。RFC 8725 3.1。#819）
            if (JwsFactory.MatchJwkAlg && !JwsFactory.HasMatchingJwkAlg(jwk, alg))
            {
                return null;
            }

            try
            {
                if (JwsFactory.GetKty(alg) == JwtConst.RSA)
                {
                    // RSA の 6 つは同じ鍵なので、変換器のハッシュは結果に影響しない。
                    RsaPublicKeyConverter rpkc = new RsaPublicKeyConverter(JWS_RSA.RS._256);
                    return JwsFactory.CreateFromRsaParameters(alg, rpkc.JwkToParam(jwk));
                }
                else
                {
                    EccPublicKeyConverter epkc = new EccPublicKeyConverter(JwsFactory.GetES(alg));
                    return JwsFactory.CreateFromEcParameters(alg, epkc.JwkToParam(jwk));
                }
            }
            catch (Exception)
            {
                // 項目が無い・BASE64URL でない（外から来た値なので、例外にしない）。
                return null;
            }
        }

        /// <summary>RSA の鍵のパラメタから、JWS を作る</summary>
        /// <param name="alg">alg（RS* / PS*）</param>
        /// <param name="param">RSAParameters（秘密鍵を含めれば署名もできる）</param>
        /// <returns>JWS（alg が RSA でなければ null）</returns>
        /// <remarks>自由に利用できる。鍵が 2048 ビットより短ければ ArgumentException（RFC 7518 3.3・3.5。#816）。</remarks>
        public static JWS CreateFromRsaParameters(string alg, RSAParameters param)
        {
            if (alg == JwtConst.RS256) { return new JWS_RS256_Param(param); }
            if (alg == JwtConst.RS384) { return new JWS_RS384_Param(param); }
            if (alg == JwtConst.RS512) { return new JWS_RS512_Param(param); }
            if (alg == JwtConst.PS256) { return new JWS_PS256_Param(param); }
            if (alg == JwtConst.PS384) { return new JWS_PS384_Param(param); }
            if (alg == JwtConst.PS512) { return new JWS_PS512_Param(param); }

            return null;
        }

        /// <summary>EC の鍵のパラメタから、JWS を作る</summary>
        /// <param name="alg">alg（ES*）</param>
        /// <param name="param">ECParameters</param>
        /// <param name="isPrivate">秘密鍵か（署名するなら true）</param>
        /// <returns>JWS（alg が EC でなければ null）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static JWS CreateFromEcParameters(string alg, ECParameters param, bool isPrivate = false)
        {
            if (alg == JwtConst.ES256) { return new JWS_ES256_Param(param, isPrivate); }
            if (alg == JwtConst.ES384) { return new JWS_ES384_Param(param, isPrivate); }
            if (alg == JwtConst.ES512) { return new JWS_ES512_Param(param, isPrivate); }

            return null;
        }

        /// <summary>証明書（*.cer）から、検証する JWS を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="cerFilePath">*.cer のパス</param>
        /// <returns>JWS（扱わない alg なら null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 読めないパスでは例外になる（設定の誤りを、黙って「検証できない」にしないため）。
        /// RSA の鍵が 2048 ビットより短い証明書も ArgumentException（RFC 7518 3.3・3.5。#816）。
        /// </remarks>
        public static JWS CreateFromCertificate(string alg, string cerFilePath)
        {
            return JwsFactory.CreateFromX509(alg, cerFilePath, "");
        }

        #endregion

        #region 署名器（秘密鍵）

        /// <summary>JWK（秘密鍵）から、署名する JWS を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="jwk">JWK（秘密鍵）</param>
        /// <returns>JWS（扱わない alg・鍵が合わない場合は null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// DPoP の証明や private_key_jwt のアサーションを、クライアントが自分の鍵で作るときに使う。
        /// 自分の鍵なので、読めなければ例外にする。RSA の鍵が 2048 ビットより短くても ArgumentException（RFC 7518 3.3・3.5。#816）。
        /// </remarks>
        public static JWS CreateFromPrivateJwk(string alg, JObject jwk)
        {
            if (!JwsFactory.IsSameKeyType(jwk, alg))
            {
                return null;
            }

            if (JwsFactory.GetString(jwk, JwtConst.d) == null)
            {
                throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(jwk));
            }

            if (JwsFactory.GetKty(alg) == JwtConst.RSA)
            {
                RsaPrivateKeyConverter rpkc = new RsaPrivateKeyConverter(JWS_RSA.RS._256);
                return JwsFactory.CreateFromRsaParameters(alg, rpkc.JwkToParam(jwk));
            }
            else
            {
                Dictionary<string, string> dic = new Dictionary<string, string>()
                {
                    { JwtConst.crv, JwsFactory.GetString(jwk, JwtConst.crv) },
                    { JwtConst.x, JwsFactory.GetString(jwk, JwtConst.x) },
                    { JwtConst.y, JwsFactory.GetString(jwk, JwtConst.y) },
                    { JwtConst.d, JwsFactory.GetString(jwk, JwtConst.d) }
                };

                EccPrivateKeyConverter epkc = new EccPrivateKeyConverter(JwsFactory.GetES(alg));
                return JwsFactory.CreateFromEcParameters(alg, epkc.JwkToParam(dic), true);
            }
        }

        /// <summary>証明書（*.pfx）から、署名する JWS を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="pfxFilePath">*.pfx のパス</param>
        /// <param name="password">*.pfx のパスワード</param>
        /// <returns>JWS（扱わない alg なら null）</returns>
        /// <remarks>自由に利用できる。RSA の鍵が 2048 ビットより短い証明書は ArgumentException（RFC 7518 3.3・3.5。#816）。</remarks>
        public static JWS CreateFromPfx(string alg, string pfxFilePath, string password)
        {
            return JwsFactory.CreateFromX509(alg, pfxFilePath, password);
        }

        #endregion

        #region private

        /// <summary>証明書から JWS を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="path">証明書のパス</param>
        /// <param name="password">パスワード（*.cer なら空）</param>
        /// <returns>JWS（扱わない alg なら null）</returns>
        private static JWS CreateFromX509(string alg, string path, string password)
        {
            if (alg == JwtConst.RS256) { return new JWS_RS256_X509(path, password); }
            if (alg == JwtConst.RS384) { return new JWS_RS384_X509(path, password); }
            if (alg == JwtConst.RS512) { return new JWS_RS512_X509(path, password); }
            if (alg == JwtConst.PS256) { return new JWS_PS256_X509(path, password); }
            if (alg == JwtConst.PS384) { return new JWS_PS384_X509(path, password); }
            if (alg == JwtConst.PS512) { return new JWS_PS512_X509(path, password); }
            if (alg == JwtConst.ES256) { return new JWS_ES256_X509(path, password); }
            if (alg == JwtConst.ES384) { return new JWS_ES384_X509(path, password); }
            if (alg == JwtConst.ES512) { return new JWS_ES512_X509(path, password); }

            return null;
        }

        /// <summary>EC の alg に対応する JWS_ECDSA.ES</summary>
        /// <param name="alg">alg（ES*）</param>
        /// <returns>JWS_ECDSA.ES</returns>
        private static JWS_ECDSA.ES GetES(string alg)
        {
            if (alg == JwtConst.ES384) { return JWS_ECDSA.ES._384; }
            if (alg == JwtConst.ES512) { return JWS_ECDSA.ES._512; }

            return JWS_ECDSA.ES._256;
        }

        /// <summary>符号なし・ビッグ エンディアンの整数のビット数</summary>
        /// <param name="value">バイト列（先頭の 0 のバイトは数えない）</param>
        /// <returns>ビット数（0 なら 0）</returns>
        private static int GetBitLength(byte[] value)
        {
            int i = 0;

            while (i < value.Length && value[i] == 0)
            {
                i++;
            }

            if (i == value.Length)
            {
                return 0;
            }

            int bits = (value.Length - i - 1) * 8;

            for (int top = value[i]; top != 0; top >>= 1)
            {
                bits++;
            }

            return bits;
        }

        /// <summary>文字列の項目を読む（文字列でなければ null）</summary>
        /// <param name="jwk">JWK</param>
        /// <param name="name">項目名</param>
        /// <returns>値</returns>
        private static string GetString(JObject jwk, string name)
        {
            JToken token = jwk[name];
            return (token != null && token.Type == JTokenType.String) ? (string)token : null;
        }

        #endregion
    }
}
