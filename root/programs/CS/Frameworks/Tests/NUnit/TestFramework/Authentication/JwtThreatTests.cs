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
//* クラス名        ：JwtThreatTests
//* クラス日本語名  ：JWT の脅威の一覧（Public/Security/ANALYSIS.threat.md）のうち、Framework.Authentication が受け持つ行の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//**********************************************************************************

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestFramework.Authentication
{
    /// <summary>JWT の脅威の一覧（Public/Security/ANALYSIS.threat.md）のうち、Framework.Authentication が受け持つ行の単体テスト</summary>
    /// <remarks>
    /// **脅威の一覧（Public/Security/ANALYSIS.threat.md の 1 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、原典の節と、一覧の行の ID（OTR-THR-…）を並べる。
    /// </remarks>
    [TestFixture]
    public class JwtThreatTests
    {
        /// <summary>
        /// Nested JWT（JWS を入れた JWE）は、復号できても、中の JWS の署名が正しくなければ断る。
        /// 同じ JWS を崩さなければ通る（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.3（Nested JWT は、外と中の両方の暗号の処理を確かめ、どれかが通らなければ JWT 全体を断る）・2.3（JWE を復号した後、中の署名を確かめない）")]
        [Basis("OTR-THR-RFC8725-2.3-1")]
        public void NestedJwt_InnerSignatureTampered_Rejected()
        {
            JWS signer = new JWS_ES256_Param();
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string jws = signer.Create("{\"sub\":\"user01\"}");
            string payload;

            Assert.That(CmnJwtToken.Verify(jwe.Create(jws), signer, jwe, out payload), Is.True, "崩さなければ通る");

            string[] parts = jws.Split('.');
            byte[] signature = CustomEncode.FromBase64UrlString(parts[2]);
            signature[0] ^= 0x01;
            string tampered = parts[0] + "." + parts[1] + "." + CustomEncode.ToBase64UrlString(signature);

            Assert.That(CmnJwtToken.Verify(jwe.Create(tampered), signer, jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }
    }
}
