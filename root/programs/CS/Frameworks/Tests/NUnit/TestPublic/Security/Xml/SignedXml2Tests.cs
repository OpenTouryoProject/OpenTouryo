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
//* クラス名        ：SignedXml2Tests
//* クラス日本語名  ：SignedXml2（XML 署名）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/18  玄人 幸道         新規作成（カバレッジの拡充）
//*  2026/10/19  玄人 幸道         署名の付け替え（XML Signature Wrapping）を弾くケースを追加
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/12/02  玄人 幸道         接頭辞の付いた署名（Keycloak の <dsig:Signature>）を検証できるケースを追加（#739）
//*  2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
//*  2026/12/09  玄人 幸道         署名の SignedInfo の正規化が Exclusive C14N になること、以前の Inclusive C14N の署名も検証できることのテストを足した（#763）
//*  2026/12/10  玄人 幸道         XXE（外へ取りに行かない）・XML 爆弾（上限で XmlException）のテストを足した（#753）
//*  2026/12/10  玄人 幸道         署名の対象を ID 属性で探すようになったので、ID と名前が違う入れ子の要素を署名・検証できるテストを足した（#769）
//*  2026/12/11  玄人 幸道         Verify が DTD を処理せず、DTD を含む・読めない XML で false を返すようになったので、XXE・XML 爆弾の期待値を替え、
//*                                DTD を付けた正しい署名・整形式でない XML・署名の要素の中身を壊した XML のテストを足した（#770）
//*  2026/12/11  玄人 幸道         Create が署名を付ける先をただ 1 つに決められないとき（ID と wsu:Id が同じ値・ID が無い）、署名を作らないテストを足した（#776）
//*  2026/12/11  玄人 幸道         wsu:Id だけを持つ要素には署名できない（CryptographicException）ことを確かめ、誤っていたコメントを直した（#776）
//*  2026/12/16  玄人 幸道         RSA の鍵が 2048 ビットより短ければ、Create が ArgumentException、Verify が false になるテストを足し、
//*                                ほかのテストの鍵を 2048 ビットにした（net48 の RSA.Create() は 1024 ビット。#828）
//*  2026/12/16  玄人 幸道         受ける署名の方式（SignatureMethod・DigestMethod）の一覧を渡す Verify のテストを足した（#822）
//*  2027/01/01  玄人 幸道         似た実装の advisory の型（KeyInfo の鍵・HMAC・DigestValue のコメント・参照が 2 つ・根が 2 つ・変換の数）で、Verify が false になるテストを足した（#879）
//*  2027/01/02  玄人 幸道         信頼する鍵で署名した、XSLT の変換を持つ文書で、Verify が false になるテストを足した（XML Signature Best Practices の Best Practice 3。#875）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Xml;

namespace TestPublic.Security.Xml
{
    /// <summary>SignedXml2（XML 署名）の単体テスト</summary>
    /// <remarks>
    /// 対象の要素は、ID 属性が一致する、文書の中でただ 1 つの要素（入れ子でもよい。#769。以前は XmlLib.GetXmlNodeById で、ルート以下は要素名で探していた）。
    /// 入れ子の署名の後退テストは Golden の EncAndDecUtilCUI にもある。
    /// </remarks>
    [TestFixture]
    public class SignedXml2Tests
    {
        /// <summary>署名する XML（Golden と同じ形）</summary>
        private const string Xml = "<xml><a ID=\"a\"><b ID=\"b\"><c>value</c></b></a></xml>";

        /// <summary>署名した要素は、同じ鍵で検証できる。文字列でも XmlDocument でも作れる。</summary>
        [Test]
        public void CreateAndVerify()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                string signed = sx.Create(Xml, "b").OuterXml;
                Assert.That(signed, Does.Contain("<Signature"));
                Assert.That(sx.Verify(signed, "b"), Is.True);

                XmlDocument doc = new XmlDocument();
                doc.LoadXml(Xml);
                Assert.That(sx.Verify(sx.Create(doc, "a").OuterXml, "a"), Is.True);
            }
        }

        /// <summary>入れ子（内側 b を署名した後、外側 a を署名）でも、両方とも検証できる。</summary>
        [Test]
        [Basis("設計：SignedXml2 の summary（ネストした XML の署名・検証）")]
        public void Nested()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                string signed = sx.Create(sx.Create(Xml, "b").OuterXml, "a").OuterXml;

                Assert.That(sx.Verify(signed, "b"), Is.True);
                Assert.That(sx.Verify(signed, "a"), Is.True);
            }
        }

        /// <summary>
        /// ID と名前が違う入れ子の要素（SAML の Response の中の Assertion の形）を、署名・検証できる。
        /// 署名した要素を書き換えると失敗し、同じ ID の要素が 2 つあれば失敗する（#769）。
        /// 2026/12/10 までは、入れ子の要素を「ID と同じ名前の要素」で探しており、Create は例外、Verify は false だった。
        /// </summary>
        [Test]
        [Basis("W3C XML Signature 1.1 4.4.3.3（同じ文書の URI「#xxx」は、ID が xxx の要素を指す）")]
        public void NestedElement_IdDiffersFromName()
        {
            const string xml = "<Response ID='r1'><Issuer>idp</Issuer><Assertion ID='a1'><NameID>user01</NameID></Assertion></Response>";

            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                string signed = sx.Create(xml, "a1").OuterXml;
                Assert.That(signed, Does.Contain("</NameID><Signature"), "署名は Assertion の直下に付く");
                Assert.That(sx.Verify(signed, "a1"), Is.True, "入れ子の Assertion の署名を検証できる");

                Assert.That(sx.Verify(signed.Replace(">user01<", ">admin<"), "a1"), Is.False, "署名した要素の書き換え");
                Assert.That(sx.Verify(signed.Replace("<Issuer>idp</Issuer>", "<Issuer>idp</Issuer><X ID='a1' />"), "a1"), Is.False,
                    "同じ ID の要素が 2 つ");
            }
        }

        /// <summary>
        /// ID の一致する要素が 2 つある文書には、署名を作れない（#769。quality-reviewer の指摘。SignedXml2.Create の remarks）。
        /// #776 からは、Create が署名を付ける先を決められずに、署名を計算する前に CryptographicException を投げる
        /// （以前は .NET の SignedXml が参照（#x）を解決できずに、同じ型の例外を投げていた）。
        /// </summary>
        [Test]
        [Observation("例外の型（CryptographicException）は .NET の SignedXml の振る舞いを写した。SignedXml2 に約束は無い")]
        public void DuplicateId_Create_Throws()
        {
            const string xml = "<R ID='r1'><x ID='x'><V>1</V></x><A ID='x'><V>2</V></A></R>";

            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                Assert.That(() => sx.Create(xml, "x"), Throws.InstanceOf<CryptographicException>(), "ID の一致する要素が 2 つ");
            }
        }

        /// <summary>
        /// .NET の SignedXml が参照（#x）を解決できても、ID 属性の数え方（ローカル名が id。接頭辞の付いた wsu:Id も）で 2 つあれば、署名を作らない（#776）。
        /// 以前は従来の探し方（XmlLib.GetXmlNodeById：名前で探す）に任せて、NullReferenceException になっていた。
        /// ID の一致する要素が無いときも、署名を作らない。
        /// wsu:Id だけを持つ要素は、ただ 1 つでも、.NET の SignedXml が参照を解決できずに CryptographicException になる。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Create の remarks（署名を付ける先がただ 1 つに決まらなければ、CryptographicException。#776）")]
        public void TargetNotUnique_Create_Throws()
        {
            const string xml = "<R xmlns:wsu='urn:wsu'><A ID='x'><V>1</V></A><B wsu:Id='x'><V>2</V></B></R>";

            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                Assert.That(() => sx.Create(xml, "x"),
                    Throws.InstanceOf<CryptographicException>().With.Message.Contains("Found: 2"), "ID（ID と wsu:Id）の一致する要素が 2 つ");
                Assert.That(() => sx.Create("<R ID='x' xmlns:wsu='urn:wsu'><A wsu:Id='x' /></R>", "x"),
                    Throws.InstanceOf<CryptographicException>().With.Message.Contains("Found: 2"), "ルート要素と入れ子の要素（quality-reviewer の指摘）");
                Assert.That(() => sx.Create("<R xmlns:wsu='urn:wsu'><A ID='x' /><x wsu:Id='x' /></R>", "x"),
                    Throws.InstanceOf<CryptographicException>().With.Message.Contains("Found: 2"), "ID と同じ名前の要素（以前は、そこに署名を付けていた）");
                Assert.That(() => sx.Create(xml, "none"),
                    Throws.InstanceOf<CryptographicException>().With.Message.Contains("Found: 0"), "ID の一致する要素が無い");

                // 署名を付ける先がただ 1 つに決まれば、そこに署名を付ける（ほかの要素の wsu:Id は、別の値なら数えない）
                XmlDocument signed = sx.Create("<R xmlns:wsu='urn:wsu'><A ID='a'><V>1</V></A><B wsu:Id='b'><V>2</V></B></R>", "a");
                Assert.That(signed.DocumentElement["A"]["Signature", "http://www.w3.org/2000/09/xmldsig#"], Is.Not.Null);
                Assert.That(sx.Verify(signed.OuterXml, "a"), Is.True);

                // **接頭辞の付いた ID 属性（wsu:Id）だけを持つ要素には、ただ 1 つでも署名できない。**
                //   署名を付ける先は決まるが、.NET の SignedXml が参照（#b）を、接頭辞の無い Id・id・ID の属性でしか解決できない
                Assert.That(() => sx.Create("<R xmlns:wsu='urn:wsu'><A ID='a'><V>1</V></A><B wsu:Id='b'><V>2</V></B></R>", "b"),
                    Throws.InstanceOf<CryptographicException>(), "wsu:Id だけを持つ要素");
            }
        }

        /// <summary>署名した後で内容を書き換えると、検証に失敗する。違う鍵でも失敗する。</summary>
        [Test]
        public void Tampered_OrOtherKey_False()
        {
            using (RSA rsa = RSA.Create(2048))
            using (RSA other = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;

                Assert.That(sx.Verify(signed.Replace(">value<", ">evil<"), "b"), Is.False);
                Assert.That(new SignedXml2(other).Verify(signed, "b"), Is.False);
            }
        }

        /// <summary>
        /// **署名の付け替え（XML Signature Wrapping）を弾く。**
        /// 正当に署名された断片（Reference は「#b」）を文書内に残したまま、
        /// 消費する要素（ここでは id="z"）を差し替えても、検証は通らない。
        /// Verify は「署名が referenceId を指していること」を突き合わせる。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify の注記（署名の付け替え対策）（署名が、検証する要素ちょうど 1 つ（#referenceId）を指していること）")]
        public void SignatureWrapping_WrongReference_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                // b を署名（Reference は「#b」）。この断片は、それ自体は正当に署名されている。
                XmlDocument signedDoc = sx.Create(Xml, "b");
                string signatureXml = signedDoc
                    .SelectSingleNode("//*[local-name()='Signature']").OuterXml;

                // 付け替え：ルート z（消費される側）に、署名が守っていない evil を入れ、
                //           署名が守っている b（署名時のまま）と、b を指す署名を同居させる。
                string wrapped =
                    "<z ID=\"z\"><c>evil</c>"
                    + "<b ID=\"b\"><c>value</c></b>"
                    + signatureXml
                    + "</z>";

                // 署名は「#b」を指すので、z としては通らない（Uri の不一致）。
                Assert.That(sx.Verify(wrapped, "z"), Is.False);
            }
        }

        /// <summary>
        /// **同じ id の要素が複数ある応答を弾く。**
        /// 署名された b のほかに、同じ id="b" の偽ノードを足しても、検証は通らない。
        /// （CheckSignature がどちらを検証するかに依存させない。）
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify の注記（署名の付け替え対策）（referenceId の id を持つ要素が、文書内でちょうど 1 つで、それが検証する要素であること）")]
        public void SignatureWrapping_DuplicateId_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                string signed = sx.Create(Xml, "b").OuterXml;

                // 署名済みの b の後ろに、同じ id="b" の偽ノードを足す。
                string duplicated = signed.Replace(
                    "</b></a>", "</b><b ID=\"b\"><c>evil</c></b></a>");

                Assert.That(sx.Verify(duplicated, "b"), Is.False);
            }
        }

        /// <summary>壊れた署名・対象に Signature が無い場合は、例外ではなく false を返す。</summary>
        [Test]
        [Basis("設計：SignedXml2.Verify の注記（署名が壊れている・解釈できない場合は、例外を投げずに検証失敗）")]
        public void Malformed_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);

                // Signature を持たない文書
                Assert.That(sx.Verify("<xml><b ID=\"b\"><c>value</c></b></xml>", "b"), Is.False);

                // 名前空間の無い Signature だけを持つ文書（XML 署名の要素ではない。#739）
                Assert.That(sx.Verify("<xml><b ID=\"b\"><c>value</c><Signature /></b></xml>", "b"), Is.False);
            }
        }

        #region 接頭辞の付いた署名（#739）

        /// <summary>
        /// **Keycloak（26.8.1）が返した SAML2 の応答**（HTTP-POST Binding の SAMLResponse を Base64 のまま）。
        /// Response（ID="ID_de465c16-..."）に、**接頭辞の付いた署名 &lt;dsig:Signature&gt;**（RSA-SHA256・exc-c14n）がある。
        /// 署名の鍵は、Samples4SpRp の Keycloak（テスト用の realm「sprp」）が起動時に作ったもので、証明書は応答の KeyInfo にある。
        /// 値はテスト利用者のもの（秘密は含まない）。
        /// </summary>
        private const string KeycloakResponseBase64 =
            "PHNhbWxwOlJlc3BvbnNlIHhtbG5zOnNhbWxwPSJ1cm46b2FzaXM6bmFtZXM6dGM6U0FNTDoyLjA6cHJvdG9jb2wiIHhtbG5zOnNh"
            + "bWw9InVybjpvYXNpczpuYW1lczp0YzpTQU1MOjIuMDphc3NlcnRpb24iIERlc3RpbmF0aW9uPSJodHRwczovL2xvY2FsaG9zdDo0"
            + "NDMzNC9Ib21lL1NhbWwyQXNzZXJ0aW9uQ29uc3VtZXJTZXJ2aWNlIiBJRD0iSURfZGU0NjVjMTYtNmNmZi00YTU1LTk5N2QtZjMw"
            + "ZGJmODJjZGU1IiBJblJlc3BvbnNlVG89InMyM2NhOGNkNmQ4ZjQ0NGM5YTgzOTJkYjJhYzkzZTcxNWMiIElzc3VlSW5zdGFudD0i"
            + "MjAyNi0xMi0wMlQwNTo1Mjo1OC4yMjBaIiBWZXJzaW9uPSIyLjAiPjxzYW1sOklzc3Vlcj5odHRwczovL2xvY2FsaG9zdDo0NDMy"
            + "MC9yZWFsbXMvc3BycDwvc2FtbDpJc3N1ZXI+PGRzaWc6U2lnbmF0dXJlIHhtbG5zOmRzaWc9Imh0dHA6Ly93d3cudzMub3JnLzIw"
            + "MDAvMDkveG1sZHNpZyMiPjxkc2lnOlNpZ25lZEluZm8+PGRzaWc6Q2Fub25pY2FsaXphdGlvbk1ldGhvZCBBbGdvcml0aG09Imh0"
            + "dHA6Ly93d3cudzMub3JnLzIwMDEvMTAveG1sLWV4Yy1jMTRuIyIvPjxkc2lnOlNpZ25hdHVyZU1ldGhvZCBBbGdvcml0aG09Imh0"
            + "dHA6Ly93d3cudzMub3JnLzIwMDEvMDQveG1sZHNpZy1tb3JlI3JzYS1zaGEyNTYiLz48ZHNpZzpSZWZlcmVuY2UgVVJJPSIjSURf"
            + "ZGU0NjVjMTYtNmNmZi00YTU1LTk5N2QtZjMwZGJmODJjZGU1Ij48ZHNpZzpUcmFuc2Zvcm1zPjxkc2lnOlRyYW5zZm9ybSBBbGdv"
            + "cml0aG09Imh0dHA6Ly93d3cudzMub3JnLzIwMDAvMDkveG1sZHNpZyNlbnZlbG9wZWQtc2lnbmF0dXJlIi8+PGRzaWc6VHJhbnNm"
            + "b3JtIEFsZ29yaXRobT0iaHR0cDovL3d3dy53My5vcmcvMjAwMS8xMC94bWwtZXhjLWMxNG4jIi8+PC9kc2lnOlRyYW5zZm9ybXM+"
            + "PGRzaWc6RGlnZXN0TWV0aG9kIEFsZ29yaXRobT0iaHR0cDovL3d3dy53My5vcmcvMjAwMS8wNC94bWxlbmMjc2hhMjU2Ii8+PGRz"
            + "aWc6RGlnZXN0VmFsdWU+MEdhMVkxeWh5TmFiNVVjQjEwSHM5V3NZcDRlcm1CZ0xSMzJXait3S0NMZz08L2RzaWc6RGlnZXN0VmFs"
            + "dWU+PC9kc2lnOlJlZmVyZW5jZT48L2RzaWc6U2lnbmVkSW5mbz48ZHNpZzpTaWduYXR1cmVWYWx1ZT5oYzBYb2VDZWVJWWVqSGlo"
            + "aTkwR3J2MzZRYzJHSHNoelNPOURaVUorbU9UcWxWQ25RT2lCRHM2KzRQK1hhMkhNa3lRcHB4QU1wNWtEMzNWM1A0SHFoTjRyQTJs"
            + "TGJHMUtDdUs5RW5VU1hQMVVrZ215aG1tcUlDQlRnczE3a0ZyUmxCUXB2OWF2RFV4UUhrL1BhMXU5MnJFWlRYQzIwc211SVVRWmNS"
            + "Q0N3NU9FYUQ1WEJBM3ZXMWdIY3BJK3ZhcmJwZnlNbzlpSml2dHR6ZmQzMDhhSzVjMkZ0NU9JaE5IU3B3UGJjQlpCT0NFTkhhNzk0"
            + "aTdIc2ZES0dSRFFrKzFKK3dtUCtKTHU0ajNEdTNDTG5BNCtoTTFXblY4dGxtQ3czOHZ4ZVRYYy9KUzI3VUZXblJaSHhhbCtaa2ZV"
            + "YTFybG4zRW9iQnBaYU9jY3RGVFF3cHVhRUE9PTwvZHNpZzpTaWduYXR1cmVWYWx1ZT48ZHNpZzpLZXlJbmZvPjxkc2lnOktleU5h"
            + "bWU+VTVkTkdtU1NlQmM0bXhGUE1UXzBJQ3NDRUFrZm52eWJnWnR6OEZmb05nYzwvZHNpZzpLZXlOYW1lPjxkc2lnOlg1MDlEYXRh"
            + "Pjxkc2lnOlg1MDlDZXJ0aWZpY2F0ZT5NSUlDbHpDQ0FYOENCZ0dpTlUwejF6QU5CZ2txaGtpRzl3MEJBUXNGQURBUE1RMHdDd1lE"
            + "VlFRRERBUnpjSEp3TUI0WERUSTJNVEl3TWpBMU5EZ3dNVm9YRFRNMk1USXdNakExTkRrME1Wb3dEekVOTUFzR0ExVUVBd3dFYzNC"
            + "eWNEQ0NBU0l3RFFZSktvWklodmNOQVFFQkJRQURnZ0VQQURDQ0FRb0NnZ0VCQVBIV3k1d1VBUFJ1bnBLNkNYYkxSa2pXcFV2eDB5"
            + "bEhFcWNwamtjODdOM0h0SmNPeFpBN1ZOUENnbkhob1VpaEZJUkh4c1lHVlJJTHoxSEJ6THdESXQrUWJoejk3ejAvVkw3bytNR3By"
            + "VWtUcTZuUENxL1MzMXkvanVPMXlxak5wVEozUUZRc3o5dHFhTlkzRE5iRElOdWdGZXkybnhJMlNuQUkzRXRScmNVR1pxUHdqNDJj"
            + "RG5RY3A5T3A4ZTBhOVZDYW02dGNiTVpYenF4UG5VOXRVcUY1Tklac3k1eTR1dHZ0cDJ4UnJoNnVSU24wQm5PMExhN283d0dmbUh0"
            + "UHRsemJGMU1DSGpqdU5yTzhGS1V1UnRSN3pyZnhZZ1JURUwyajZoZUUyQW1JNit2dmlPWUV3TWRPVEt4ZVFvbjJ5aThXWHJoRTVW"
            + "OFIwRTdCUUhDOXFCTUNBd0VBQVRBTkJna3Foa2lHOXcwQkFRc0ZBQU9DQVFFQUxtMERtREswS2k4THJqSVJ2VkE1SkRyeERoRW5J"
            + "ZzA1emliNk5iNXQyUjlXa2ZzNG16YXViSHFHeG96OWxTaThUSzZxM0oyTEhsYURwWUxhVkJxb2pCdkh4TWMwbEFQZnoyUHh6VkU0"
            + "VU10MWd3WXlOa3F2WDZaOFJ5OWxzU0JxcVpDWXJIL1dyV0V4TGxIQnN2MXJEbE5IRDNuK0t6TnZIZENld1FwbmdrL0NMV2o1MHJp"
            + "OXlEcFZXUzFwbjVzN1dUVEtvQmppQnZldEhQOTB2TjVIeVNkamR3S2ZaeVhNbUk1YXN5bnZKMFNoYUFZbm1OeXBJK1VJQlF5dXdM"
            + "eXpCYk1iTHo5VjFsWFluUjhmVGJPUnMzaCtyYXpqUjMrTFU2anRsT1A5OEFiZmRKZUNmcDhOcVMybUZIbVdTTUFBT3BsL1FWMG8r"
            + "Y0M0ZWlQbU1RV3BWdz09PC9kc2lnOlg1MDlDZXJ0aWZpY2F0ZT48L2RzaWc6WDUwOURhdGE+PC9kc2lnOktleUluZm8+PC9kc2ln"
            + "OlNpZ25hdHVyZT48c2FtbHA6U3RhdHVzPjxzYW1scDpTdGF0dXNDb2RlIFZhbHVlPSJ1cm46b2FzaXM6bmFtZXM6dGM6U0FNTDoy"
            + "LjA6c3RhdHVzOlN1Y2Nlc3MiLz48L3NhbWxwOlN0YXR1cz48c2FtbDpBc3NlcnRpb24gSUQ9IklEXzhhZTljOTk3LTAxNzQtNGJl"
            + "Ny1iMDZmLTM0YmVjODQwM2RhNyIgSXNzdWVJbnN0YW50PSIyMDI2LTEyLTAyVDA1OjUyOjU4LjIyMFoiIFZlcnNpb249IjIuMCI+"
            + "PHNhbWw6SXNzdWVyPmh0dHBzOi8vbG9jYWxob3N0OjQ0MzIwL3JlYWxtcy9zcHJwPC9zYW1sOklzc3Vlcj48c2FtbDpTdWJqZWN0"
            + "PjxzYW1sOk5hbWVJRCBGb3JtYXQ9InVybjpvYXNpczpuYW1lczp0YzpTQU1MOjIuMDpuYW1laWQtZm9ybWF0OnBlcnNpc3RlbnQi"
            + "PkctYTE2NDE5MjktNzNmMS00ODY4LWJiNDgtN2FkMzU2NDY5MmZlPC9zYW1sOk5hbWVJRD48c2FtbDpTdWJqZWN0Q29uZmlybWF0"
            + "aW9uIE1ldGhvZD0idXJuOm9hc2lzOm5hbWVzOnRjOlNBTUw6Mi4wOmNtOmJlYXJlciI+PHNhbWw6U3ViamVjdENvbmZpcm1hdGlv"
            + "bkRhdGEgSW5SZXNwb25zZVRvPSJzMjNjYThjZDZkOGY0NDRjOWE4MzkyZGIyYWM5M2U3MTVjIiBOb3RPbk9yQWZ0ZXI9IjIwMjYt"
            + "MTItMDJUMDU6NTc6NTYuMjIwWiIgUmVjaXBpZW50PSJodHRwczovL2xvY2FsaG9zdDo0NDMzNC9Ib21lL1NhbWwyQXNzZXJ0aW9u"
            + "Q29uc3VtZXJTZXJ2aWNlIi8+PC9zYW1sOlN1YmplY3RDb25maXJtYXRpb24+PC9zYW1sOlN1YmplY3Q+PHNhbWw6Q29uZGl0aW9u"
            + "cyBOb3RCZWZvcmU9IjIwMjYtMTItMDJUMDU6NTI6NTYuMjIwWiIgTm90T25PckFmdGVyPSIyMDI2LTEyLTAyVDA1OjUzOjU2LjIy"
            + "MFoiPjxzYW1sOkF1ZGllbmNlUmVzdHJpY3Rpb24+PHNhbWw6QXVkaWVuY2U+aHR0cDovL2Y1MzQ2OWMxN2M1YTQzMmY4NmNlNTYz"
            + "Yjc4MDVhYjg5PC9zYW1sOkF1ZGllbmNlPjwvc2FtbDpBdWRpZW5jZVJlc3RyaWN0aW9uPjwvc2FtbDpDb25kaXRpb25zPjxzYW1s"
            + "OkF1dGhuU3RhdGVtZW50IEF1dGhuSW5zdGFudD0iMjAyNi0xMi0wMlQwNTo1Mjo1OC4yMjBaIiBTZXNzaW9uSW5kZXg9Im5HZkpZ"
            + "VXdoSUx3cGdMOGlBZ1h4a2xzbjo6YjM4NGZkOTItYjVhMi00NzlmLWI4MjEtZDgxMzcxNzVhZmIwIiBTZXNzaW9uTm90T25PckFm"
            + "dGVyPSIyMDI2LTEyLTAyVDE1OjUyOjU4LjIyMFoiPjxzYW1sOkF1dGhuQ29udGV4dD48c2FtbDpBdXRobkNvbnRleHRDbGFzc1Jl"
            + "Zj51cm46b2FzaXM6bmFtZXM6dGM6U0FNTDoyLjA6YWM6Y2xhc3Nlczp1bnNwZWNpZmllZDwvc2FtbDpBdXRobkNvbnRleHRDbGFz"
            + "c1JlZj48L3NhbWw6QXV0aG5Db250ZXh0Pjwvc2FtbDpBdXRoblN0YXRlbWVudD48c2FtbDpBdHRyaWJ1dGVTdGF0ZW1lbnQ+PHNh"
            + "bWw6QXR0cmlidXRlIE5hbWU9Im1haWwiIE5hbWVGb3JtYXQ9InVybjpvYXNpczpuYW1lczp0YzpTQU1MOjIuMDphdHRybmFtZS1m"
            + "b3JtYXQ6YmFzaWMiPjxzYW1sOkF0dHJpYnV0ZVZhbHVlIHhtbG5zOnhzPSJodHRwOi8vd3d3LnczLm9yZy8yMDAxL1hNTFNjaGVt"
            + "YSIgeG1sbnM6eHNpPSJodHRwOi8vd3d3LnczLm9yZy8yMDAxL1hNTFNjaGVtYS1pbnN0YW5jZSIgeHNpOnR5cGU9InhzOnN0cmlu"
            + "ZyI+dGFuYWthQGV4YW1wbGUuY29tPC9zYW1sOkF0dHJpYnV0ZVZhbHVlPjwvc2FtbDpBdHRyaWJ1dGU+PC9zYW1sOkF0dHJpYnV0"
            + "ZVN0YXRlbWVudD48L3NhbWw6QXNzZXJ0aW9uPjwvc2FtbHA6UmVzcG9uc2U+";

        /// <summary>Keycloak の応答の、署名した要素（Response）の ID</summary>
        private const string KeycloakResponseId = "ID_de465c16-6cff-4a55-997d-f30dbf82cde5";

        /// <summary>Keycloak の応答を XML の文字列にし、署名の証明書（KeyInfo）の公開鍵を取り出す</summary>
        /// <param name="rsa">RSA（署名を検証する鍵）</param>
        /// <returns>XML の文字列</returns>
        private static string LoadKeycloakResponse(out RSA rsa)
        {
            string xml = Encoding.UTF8.GetString(Convert.FromBase64String(SignedXml2Tests.KeycloakResponseBase64));

            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("ds", "http://www.w3.org/2000/09/xmldsig#");
            string cert = doc.SelectSingleNode("//ds:X509Certificate", ns).InnerText;

            rsa = new X509Certificate2(Convert.FromBase64String(cert)).GetRSAPublicKey();
            return xml;
        }

        /// <summary>
        /// **接頭辞の付いた署名（&lt;dsig:Signature&gt;）も検証できる**（#739）。
        /// 接頭辞は名前空間の別名でしかない。直す前は、署名の要素を名前（Signature）だけで探していたので、見つからずに false だった。
        /// </summary>
        [Test]
        [Basis("別実装：Keycloak 26.8.1 が署名した SAML2 の応答（.NET の SignedXml.CheckSignature でも検証できる）")]
        [Basis("#739")]
        public void PrefixedSignature_Keycloak_True()
        {
            RSA rsa;
            string xml = SignedXml2Tests.LoadKeycloakResponse(out rsa);
            using (rsa)
            {
                Assert.That(xml, Does.Contain("<dsig:Signature "));
                Assert.That(new SignedXml2(rsa).Verify(xml, SignedXml2Tests.KeycloakResponseId), Is.True);
            }
        }

        /// <summary>接頭辞の付いた署名でも、署名した後で内容を書き換えれば、検証に失敗する。違う鍵でも失敗する。</summary>
        [Test]
        [Basis("#739")]
        public void PrefixedSignature_Keycloak_TamperedOrOtherKey_False()
        {
            RSA rsa;
            string xml = SignedXml2Tests.LoadKeycloakResponse(out rsa);
            using (rsa)
            using (RSA other = RSA.Create(2048))
            {
                string tampered = xml.Replace(">tanaka@example.com<", ">evil@example.com<");
                Assert.That(tampered, Is.Not.EqualTo(xml));
                Assert.That(new SignedXml2(rsa).Verify(tampered, SignedXml2Tests.KeycloakResponseId), Is.False);
                Assert.That(new SignedXml2(other).Verify(xml, SignedXml2Tests.KeycloakResponseId), Is.False);
            }
        }

        /// <summary>
        /// **XML 署名の名前空間でない Signature 要素は、署名として読まない**（#739）。
        /// 対象の要素の中に、別の名前空間の &lt;Signature&gt; を先に置いてから署名する（その後ろに xmldsig の署名が付く）。
        /// 直す前は、名前だけで探して先頭の別の名前空間の要素を拾い、false だった。直した後は xmldsig の署名を読み、true になる。
        /// </summary>
        [Test]
        [Basis("#739")]
        public void SignatureInOtherNamespace_Ignored_True()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string xml = "<xml><a ID=\"a\"><b ID=\"b\"><Signature xmlns=\"urn:example:other\" /><c>value</c></b></a></xml>";

                string signed = sx.Create(xml, "b").OuterXml;
                Assert.That(signed.IndexOf("urn:example:other"), Is.LessThan(signed.IndexOf("http://www.w3.org/2000/09/xmldsig#\"")));
                Assert.That(sx.Verify(signed, "b"), Is.True);
                Assert.That(sx.Verify(signed.Replace(">value<", ">evil<"), "b"), Is.False);
            }
        }

        #endregion

        #region 正規化（#763）

        /// <summary>Exclusive C14N の URI</summary>
        private const string ExcC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";

        /// <summary>Inclusive C14N の URI（SignedXml の既定）</summary>
        private const string C14N = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";

        /// <summary>
        /// **作る署名の SignedInfo の正規化は Exclusive C14N**（#763）。
        /// 以前は SignedXml の既定（Inclusive C14N）のままで、Exclusive C14N しか受けない SAML の SP（ITfoxtec.Identity.Saml2）が検証できなかった。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 5.4.3（SAML のメッセージの署名は Exclusive Canonicalization を使うべき）")]
        [Basis("#763")]
        public void Create_SignedInfoIsExclusiveC14N()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                XmlDocument signed = new SignedXml2(rsa).Create(Xml, "b");

                XmlNamespaceManager ns = new XmlNamespaceManager(signed.NameTable);
                ns.AddNamespace("ds", "http://www.w3.org/2000/09/xmldsig#");
                Assert.That(signed.SelectSingleNode("//ds:SignedInfo/ds:CanonicalizationMethod/@Algorithm", ns).Value, Is.EqualTo(ExcC14N));
                Assert.That(signed.SelectSingleNode("//ds:Reference/ds:Transforms/ds:Transform[2]/@Algorithm", ns).Value, Is.EqualTo(ExcC14N));
            }
        }

        /// <summary>
        /// **以前に作った署名（SignedInfo が Inclusive C14N）も、検証できる**（#763 の前後の互換性）。
        /// 以前の Create と同じ手順で、SignedXml の既定の正規化のまま署名する。
        /// </summary>
        [Test]
        [Basis("#763（検証は署名に書かれた正規化の方式に従うので、以前の署名も検証できる）")]
        public void Verify_InclusiveC14NSignature_True()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(Xml);

                System.Security.Cryptography.Xml.SignedXml old = new System.Security.Cryptography.Xml.SignedXml(doc) { SigningKey = rsa };
                System.Security.Cryptography.Xml.Reference reference = new System.Security.Cryptography.Xml.Reference("#b");
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigEnvelopedSignatureTransform());
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform());
                old.AddReference(reference);
                old.ComputeSignature();
                Assert.That(old.SignedInfo.CanonicalizationMethod, Is.EqualTo(C14N), "以前の署名の形");

                XmlNode b = doc.SelectSingleNode("//b");
                b.AppendChild(doc.ImportNode(old.GetXml(), true));

                SignedXml2 sx = new SignedXml2(rsa);
                Assert.That(sx.Verify(doc.OuterXml, "b"), Is.True);
                Assert.That(sx.Verify(doc.OuterXml.Replace(">value<", ">evil<"), "b"), Is.False);
            }
        }

        #endregion

        #region 鍵の長さ（#828）

        /// <summary>
        /// **RSA の鍵が 2048 ビットより短ければ、署名を作らずに ArgumentException**（#828）。
        /// 2026/12/16 までは、1024 ビットの鍵でも署名を作っていた。
        /// </summary>
        [Test]
        [Basis("NIST SP 800-131A Rev. 2 3 節 Table 2（2048 ビット未満の RSA で署名を作るのは Disallowed）")]
        [Basis("#828")]
        public void Create_ShortRsaKey_Throws()
        {
            using (RSA rsa = RSA.Create(1024))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                Assert.That(() => sx.Create(Xml, "b"), Throws.ArgumentException, "文字列");

                XmlDocument doc = new XmlDocument();
                doc.LoadXml(Xml);
                Assert.That(() => sx.Create(doc, "b"), Throws.ArgumentException, "XmlDocument");
                Assert.That(doc.OuterXml, Does.Not.Contain("Signature"), "署名を付けない");
            }
        }

        /// <summary>
        /// **RSA の鍵が 2048 ビットより短ければ、正しい署名でも、例外を投げずに false**（#828）。
        /// 署名は、SignedXml2.Create と同じ形（Exclusive C14N）で、SignedXml で直接作る（Create は短い鍵で断るため）。
        /// 2026/12/16 までは、true を返していた。
        /// </summary>
        [Test]
        [Basis("NIST SP 800-131A Rev. 2 3 節 Table 2（2048 ビット未満の RSA の検証は Legacy use。SAML のメッセージは保存した署名ではないので断る）")]
        [Basis("#828")]
        public void Verify_ShortRsaKey_False()
        {
            using (RSA rsa = RSA.Create(1024))
            {
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(Xml);

                System.Security.Cryptography.Xml.SignedXml signedXml = new System.Security.Cryptography.Xml.SignedXml(doc) { SigningKey = rsa };
                signedXml.SignedInfo.CanonicalizationMethod = ExcC14N;
                System.Security.Cryptography.Xml.Reference reference = new System.Security.Cryptography.Xml.Reference("#b");
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigEnvelopedSignatureTransform());
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform());
                signedXml.AddReference(reference);
                signedXml.ComputeSignature();
                doc.SelectSingleNode("//b").AppendChild(doc.ImportNode(signedXml.GetXml(), true));

                // 署名そのものは正しい（鍵の長さだけで断ることを確かめる）
                System.Security.Cryptography.Xml.SignedXml check = new System.Security.Cryptography.Xml.SignedXml(doc);
                check.LoadXml((XmlElement)doc.GetElementsByTagName("Signature", "http://www.w3.org/2000/09/xmldsig#")[0]);
                Assert.That(check.CheckSignature(rsa), Is.True, "署名は正しい");

                bool result = true;
                Assert.That(() => result = new SignedXml2(rsa).Verify(doc.OuterXml, "b"), Throws.Nothing);
                Assert.That(result, Is.False);
            }
        }

        #endregion

        #region 受ける署名の方式（#822）

        /// <summary>
        /// SignedXml2.Create と同じ形（Exclusive C14N・enveloped・対象の直下）で、署名とダイジェストの方式を指定して署名する
        /// （Create は rsa-sha256・sha256 だけを作るため）。
        /// </summary>
        /// <param name="rsa">RSA</param>
        /// <param name="signatureMethod">SignatureMethod の URI</param>
        /// <param name="digestMethod">DigestMethod の URI</param>
        /// <returns>署名した XML（b を署名）</returns>
        private static string SignWith(RSA rsa, string signatureMethod, string digestMethod)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(Xml);

            System.Security.Cryptography.Xml.SignedXml signedXml = new System.Security.Cryptography.Xml.SignedXml(doc) { SigningKey = rsa };
            signedXml.SignedInfo.CanonicalizationMethod = ExcC14N;
            signedXml.SignedInfo.SignatureMethod = signatureMethod;
            System.Security.Cryptography.Xml.Reference reference = new System.Security.Cryptography.Xml.Reference("#b") { DigestMethod = digestMethod };
            reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigEnvelopedSignatureTransform());
            reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform());
            signedXml.AddReference(reference);
            signedXml.ComputeSignature();
            doc.SelectSingleNode("//b").AppendChild(doc.ImportNode(signedXml.GetXml(), true));
            return doc.OuterXml;
        }

        /// <summary>rsa-sha256・384・512</summary>
        private static readonly string[] Sha2 = new string[] {
            System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA256Url,
            System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA384Url,
            System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA512Url };

        /// <summary>
        /// **rsa-sha1（ダイジェストも sha1）の署名は、一覧に rsa-sha1 が無ければ false、在れば true**（#822）。
        /// 一覧を渡さない版（と null）は、従来どおり受ける。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify（signatureMethods を受ける版）の remarks（SignatureMethod が一覧に無ければ false。null なら限らない）")]
        [Basis("#822")]
        public void Verify_SignatureMethods_Sha1()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string signed = SignWith(rsa,
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA1Url, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA1Url);
                SignedXml2 sx = new SignedXml2(rsa);

                Assert.That(sx.Verify(signed, "b"), Is.True, "一覧を渡さない（従来どおり）");
                Assert.That(sx.Verify(signed, "b", (string[])null), Is.True, "null（限らない）");
                Assert.That(sx.Verify(signed, "b", Sha2), Is.False, "rsa-sha256・384・512");
                Assert.That(sx.Verify(signed, "b",
                    new string[] { System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA1Url }), Is.True, "rsa-sha1 を並べる");
            }
        }

        /// <summary>
        /// **ダイジェストも限る**：rsa-sha256 で署名し、ダイジェストが sha1 なら、一覧が rsa-sha256 だけでは false（#822）。
        /// rsa-sha1 も並べれば true。一覧の方式のハッシュに当たるダイジェスト（rsa-sha256 と sha512 の組など）も受ける。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify（signatureMethods を受ける版）の remarks（DigestMethod は、一覧の方式のハッシュに当たるものだけ）")]
        [Basis("#822")]
        public void Verify_SignatureMethods_Digest()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string sha1Digest = SignWith(rsa,
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA256Url, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA1Url);

                Assert.That(sx.Verify(sha1Digest, "b"), Is.True, "署名そのものは正しい");
                Assert.That(sx.Verify(sha1Digest, "b", Sha2), Is.False, "sha1 のダイジェスト");
                Assert.That(sx.Verify(sha1Digest, "b", new string[] {
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA256Url,
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA1Url }), Is.True, "rsa-sha1 も並べる");

                string sha512Digest = SignWith(rsa,
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA256Url, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA512Url);
                Assert.That(sx.Verify(sha512Digest, "b", Sha2), Is.True, "rsa-sha256 と sha512 の組");
            }
        }

        /// <summary>
        /// Create が作る署名（rsa-sha256・sha256）は、rsa-sha256・384・512 の一覧で通る。rsa-sha512 だけの一覧では false（#822）。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify（signatureMethods を受ける版）の remarks（SignatureMethod が一覧に無ければ false）")]
        [Basis("#822")]
        public void Verify_SignatureMethods_Created()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;

                Assert.That(sx.Verify(signed, "b", Sha2), Is.True, "rsa-sha256・384・512");
                Assert.That(sx.Verify(signed, "b",
                    new string[] { System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA512Url }), Is.False, "rsa-sha512 だけ");
                Assert.That(sx.Verify(signed, "b", new string[0]), Is.False, "空の一覧");
            }
        }

        #endregion

        #region XXE・XML 爆弾（#753）

        /// <summary>署名した XML（c の値を Placeholder にしたもの。署名は合わなくなる）</summary>
        private static string SignedWithPlaceholder(RSA rsa)
        {
            string signed = new SignedXml2(rsa).Create(Xml, "b").OuterXml;
            Assert.That(signed, Does.Contain(">value<"), "前提：c の値が文字列に在る");
            return signed.Replace(">value<", ">" + XmlAttackPayloads.Placeholder + "<");
        }

        /// <summary>false を返したか、XmlException を投げたか（それ以外の例外・true はそのまま失敗にする）</summary>
        private static string FalseOrXmlException(Func<bool> verify)
        {
            try
            {
                return verify() ? "true" : "false";
            }
            catch (XmlException)
            {
                return "XmlException";
            }
        }

        /// <summary>
        /// Verify に XXE を入れた XML を渡しても、外へ取りに行かず、false を返す（DTD を処理しない。例外を投げない）。
        /// 2026/12/11 までは、本文で参照した外部の実体が、宣言されていない実体への参照として XmlException になっていた（#770）。
        /// </summary>
        [Test]
        [TestCase("外部の一般実体（URL）", "false")]
        [TestCase("外部の DTD（URL）", "false")]
        [TestCase("外部のパラメタ実体（URL）", "false")]
        [Basis("CWE-611（XML 外部実体参照の不適切な制限）")]
        [Basis("設計：SignedXml2.Verify の remarks（DTD を含む XML・読めない XML は false。#770）")]
        public void Xxe_NotFetched(string name, string expected)
        {
            using (RSA rsa = RSA.Create(2048))
            using (LoopbackListener listener = new LoopbackListener())
            {
                string xml = SignedWithPlaceholder(rsa);
                string url = listener.Url + "xxe";
                string attacked =
                    name == "外部の一般実体（URL）" ? XmlAttackPayloads.ExternalEntity(xml, url)
                    : name == "外部の DTD（URL）" ? XmlAttackPayloads.ExternalDtd(xml, url)
                    : XmlAttackPayloads.ExternalParameterEntity(xml, url);

                Assert.That(FalseOrXmlException(() => new SignedXml2(rsa).Verify(attacked, "b")), Is.EqualTo(expected), name);
                Assert.That(listener.Hits, Is.EqualTo(0), name + "：外へ取りに行かない");
            }
        }

        /// <summary>
        /// Verify に実体を展開しすぎる XML（XML 爆弾）を渡すと、DTD を処理せずに false を返す（展開しない。例外を投げない）。
        /// 2026/12/11 までは、.NET の上限（MaxCharactersFromEntities）に届くまで展開してから XmlException になっていた（#770）。所要の時間を出力に残す。
        /// </summary>
        [Test]
        [TestCase("Billion Laughs（10 倍を 9 段）")]
        [TestCase("Quadratic Blowup（50,000 文字 × 2,000 回）")]
        [Basis("CWE-776（DTD の再帰的な実体参照の不適切な制限）")]
        [Basis("設計：SignedXml2.Verify の remarks（DTD を含む XML・読めない XML は false。#770）")]
        public void Bomb_False(string name)
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string xml = SignedWithPlaceholder(rsa);
                string attacked = name.StartsWith("Billion", StringComparison.Ordinal)
                    ? XmlAttackPayloads.BillionLaughs(xml) : XmlAttackPayloads.QuadraticBlowup(xml);

                bool result = true;
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                Assert.That(() => result = new SignedXml2(rsa).Verify(attacked, "b"), Throws.Nothing, name);
                sw.Stop();
                TestContext.Out.WriteLine(name + "：" + sw.ElapsedMilliseconds + " ms");

                Assert.That(result, Is.False, name);
            }
        }

        /// <summary>
        /// 正しく署名した XML の前に DTD（使わない内部の実体）を足すと、署名は合っていても false（DTD を含む XML は読まない）。
        /// 対照として、DTD を足す前は true。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify の remarks（DTD を含む XML は、署名が正しくても false。#770）")]
        public void Doctype_SignedXml_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string signed = new SignedXml2(rsa).Create(Xml, "b").OuterXml;
                Assert.That(new SignedXml2(rsa).Verify(signed, "b"), Is.True, "前提：DTD が無ければ通る");

                string withDtd = "<!DOCTYPE xml [<!ENTITY unused \"x\">]>" + signed;
                bool result = true;
                Assert.That(() => result = new SignedXml2(rsa).Verify(withDtd, "b"), Throws.Nothing);
                Assert.That(result, Is.False);
            }
        }

        /// <summary>
        /// 署名の要素（Signature）の中身を壊すと、例外を投げずに false を返す。
        /// SignedInfo を外す・SignatureValue を Base64 でない値にする・SignatureMethod の Algorithm を空にする。
        /// </summary>
        [Test]
        [TestCase("SignedInfo を外す")]
        [TestCase("SignatureValue を Base64 でない値にする")]
        [TestCase("SignatureMethod の Algorithm を空にする")]
        [Basis("設計：SignedXml2.Verify の remarks（署名の要素の中身が壊れている・解釈できないときも false）")]
        public void BrokenSignatureElement_False(string name)
        {
            using (RSA rsa = RSA.Create(2048))
            {
                XmlDocument doc = new SignedXml2(rsa).Create(Xml, "b");
                XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("ds", System.Security.Cryptography.Xml.SignedXml.XmlDsigNamespaceUrl);
                Assert.That(new SignedXml2(rsa).Verify(doc.OuterXml, "b"), Is.True, "前提：壊す前は通る");

                if (name.StartsWith("SignedInfo", StringComparison.Ordinal))
                {
                    XmlNode si = doc.SelectSingleNode("//ds:SignedInfo", ns);
                    si.ParentNode.RemoveChild(si);
                }
                else if (name.StartsWith("SignatureValue", StringComparison.Ordinal))
                {
                    doc.SelectSingleNode("//ds:SignatureValue", ns).InnerText = "!!!not-base64!!!";
                }
                else
                {
                    ((XmlElement)doc.SelectSingleNode("//ds:SignatureMethod", ns)).SetAttribute("Algorithm", "");
                }

                bool result = true;
                Assert.That(() => result = new SignedXml2(rsa).Verify(doc.OuterXml, "b"), Throws.Nothing, name);
                Assert.That(result, Is.False, name);
            }
        }

        /// <summary>整形式でない XML を渡すと、例外を投げずに false を返す。</summary>
        [Test]
        [TestCase("<a><b ID=\"b\">")]
        [TestCase("not xml")]
        [TestCase("")]
        [Basis("設計：SignedXml2.Verify の remarks（読めない XML は false。#770）")]
        public void Malformed_False(string xml)
        {
            using (RSA rsa = RSA.Create(2048))
            {
                bool result = true;
                Assert.That(() => result = new SignedXml2(rsa).Verify(xml, "b"), Throws.Nothing);
                Assert.That(result, Is.False);
            }
        }

        #endregion

        #region 似た実装の advisory の型（#879）

        /// <summary>
        /// SignedXml2.Create と同じ形（Exclusive C14N・enveloped・b の直下）で、参照・鍵を組み立てて署名する（#879）。
        /// </summary>
        /// <param name="xml">署名する XML（b を持つ）</param>
        /// <param name="configure">参照・KeyInfo を足す</param>
        /// <param name="compute">署名を計算する</param>
        /// <returns>署名した XML</returns>
        private static string SignCustom(string xml,
            Action<System.Security.Cryptography.Xml.SignedXml> configure,
            Action<System.Security.Cryptography.Xml.SignedXml> compute)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);

            System.Security.Cryptography.Xml.SignedXml signedXml = new System.Security.Cryptography.Xml.SignedXml(doc);
            signedXml.SignedInfo.CanonicalizationMethod = ExcC14N;
            configure(signedXml);
            compute(signedXml);
            doc.SelectSingleNode("//b").AppendChild(doc.ImportNode(signedXml.GetXml(), true));
            return doc.OuterXml;
        }

        /// <summary>enveloped・Exclusive C14N の変換を持つ参照</summary>
        /// <param name="uri">参照の URI（#id）</param>
        /// <returns>Reference</returns>
        private static System.Security.Cryptography.Xml.Reference EnvelopedReference(string uri)
        {
            System.Security.Cryptography.Xml.Reference reference = new System.Security.Cryptography.Xml.Reference(uri);
            reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigEnvelopedSignatureTransform());
            reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform());
            return reference;
        }

        /// <summary>
        /// **署名の中の鍵（KeyInfo）では確かめない。** 書き換えた文書を攻撃者の鍵で署名し直し、その公開鍵を KeyInfo に入れても、
        /// Verify は、コンストラクタで受けた鍵で確かめるので false（pysaml2 の GHSA-5p3x-r448-pc62・xml-crypto の GHSA-2xp3-57p7-qf4v）。
        /// 対照として、.NET の SignedXml.CheckSignature()（鍵を渡さない版）は KeyInfo の鍵で確かめ、true を返すことも見る。
        /// </summary>
        [Test]
        [Basis("#879（GHSA-5p3x-r448-pc62・GHSA-2xp3-57p7-qf4v：署名の中の KeyInfo の鍵で確かめ、誰の署名でも通す）")]
        public void KeyInfoOfAttacker_False()
        {
            using (RSA trusted = RSA.Create(2048))
            using (RSA attacker = RSA.Create(2048))
            {
                string resigned = SignCustom(Xml.Replace(">value<", ">evil<"),
                    sx =>
                    {
                        sx.SigningKey = attacker;
                        sx.AddReference(EnvelopedReference("#b"));
                        sx.KeyInfo = new System.Security.Cryptography.Xml.KeyInfo();
                        sx.KeyInfo.AddClause(new System.Security.Cryptography.Xml.RSAKeyValue(attacker));
                    },
                    sx => sx.ComputeSignature());

                Assert.That(new SignedXml2(trusted).Verify(resigned, "b"), Is.False, "受けた鍵で確かめる");
                Assert.That(new SignedXml2(trusted).Verify(resigned, "b", Sha2), Is.False, "受けた鍵で確かめる（方式を限る版）");

                // 対照：署名そのものは正しい（攻撃者の鍵でなら通る。KeyInfo の鍵で確かめる .NET の版も通す）
                Assert.That(new SignedXml2(attacker).Verify(resigned, "b"), Is.True, "対照：攻撃者の鍵");
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(resigned);
                System.Security.Cryptography.Xml.SignedXml control = new System.Security.Cryptography.Xml.SignedXml(doc);
                control.LoadXml((XmlElement)doc.GetElementsByTagName("Signature", "http://www.w3.org/2000/09/xmldsig#")[0]);
                Assert.That(control.CheckSignature(), Is.True, "対照：KeyInfo の鍵で確かめる .NET の版");
            }
        }

        /// <summary>
        /// **HMAC の署名を、公開鍵を秘密にして作っても通らない**（xml-crypto の GHSA-c27r-x354-4m68。公開鍵だけを知る攻撃者が、
        /// 検証の鍵を HMAC の秘密として使わせる）。方式を限る版は SignatureMethod で断り、限らない版も、RSA の鍵では HMAC を確かめない。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify（signatureMethods を受ける版）の remarks（SignatureMethod が一覧に無ければ false。#822）")]
        [Basis("#879（GHSA-c27r-x354-4m68：HMAC の署名を、RSA の公開鍵を秘密にして通す）")]
        [Observation("方式を限らない版が false になるのは、.NET の SignedXml.CheckSignature(AsymmetricAlgorithm) が HMAC の方式を解釈できず、例外を投げるため（SignedXml2 は false にする）")]
        public void HmacWithPublicKey_False()
        {
            using (RSA trusted = RSA.Create(2048))
            {
                RSAParameters p = trusted.ExportParameters(false);
                byte[] secret = new byte[p.Modulus.Length + p.Exponent.Length];
                Buffer.BlockCopy(p.Modulus, 0, secret, 0, p.Modulus.Length);
                Buffer.BlockCopy(p.Exponent, 0, secret, p.Modulus.Length, p.Exponent.Length);

                foreach (KeyedHashAlgorithm hmac in new KeyedHashAlgorithm[] { new HMACSHA1(secret), new HMACSHA256(secret) })
                {
                    using (hmac)
                    {
                        string signed = SignCustom(Xml.Replace(">value<", ">evil<"),
                            sx => sx.AddReference(EnvelopedReference("#b")),
                            sx => sx.ComputeSignature(hmac));
                        Assert.That(signed, Does.Contain("hmac-sha"), "HMAC の方式で署名した");

                        bool result = true;
                        Assert.That(() => result = new SignedXml2(trusted).Verify(signed, "b"), Throws.Nothing);
                        Assert.That(result, Is.False, "方式を限らない版");
                        Assert.That(new SignedXml2(trusted).Verify(signed, "b", Sha2), Is.False, "方式を限る版");
                    }
                }
            }
        }

        /// <summary>
        /// **DigestValue の中のコメントで、ダイジェストを読み違えない**（xml-crypto の GHSA-x3m8-899r-f7c3）。
        /// 書き換えた内容のダイジェストをコメントに入れ、その後ろに元のダイジェストを置くと、SignedInfo の正規化（コメントを除く）は
        /// 元のままなので署名は合う。ダイジェストをコメントから読む検証は、書き換えを通してしまう。
        /// </summary>
        [Test]
        [Basis("W3C XML Signature 1.1 3.2.1（参照の検証：計算したダイジェストを DigestValue と比べ、違えば検証に失敗する）")]
        [Basis("#879（GHSA-x3m8-899r-f7c3：DigestValue の中のコメントで、ダイジェストを読み違える）")]
        public void DigestValueComment_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;
                string evil = Xml.Replace(">value<", ">evil<");

                string original = DigestValueOf(signed);
                string evilDigest = DigestValueOf(sx.Create(evil, "b").OuterXml);
                Assert.That(evilDigest, Is.Not.EqualTo(original));

                string attack = signed
                    .Replace(">value<", ">evil<")
                    .Replace("<DigestValue>" + original + "</DigestValue>",
                             "<DigestValue><!--" + evilDigest + "-->" + original + "</DigestValue>");
                Assert.That(attack, Does.Contain("<!--" + evilDigest + "-->"));

                Assert.That(sx.Verify(attack, "b"), Is.False);
                Assert.That(sx.Verify(attack, "b", Sha2), Is.False);
            }
        }

        /// <summary>
        /// 書き換えていない文書の DigestValue にコメントを入れても、値の全体（コメントを除く）で読むので、検証は通る（DigestValueComment_False の対照）。
        /// </summary>
        [Test]
        [Observation(".NET の SignedXml が DigestValue を InnerText（コメントを除くテキストの全体）で読むことを写した。SignedXml2 に約束は無い")]
        public void DigestValueComment_Unmodified_True()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;
                string original = DigestValueOf(signed);
                int half = original.Length / 2;

                string commented = signed.Replace("<DigestValue>" + original + "</DigestValue>",
                    "<DigestValue>" + original.Substring(0, half) + "<!--x-->" + original.Substring(half) + "</DigestValue>");
                Assert.That(commented, Does.Contain("<!--x-->"));

                Assert.That(sx.Verify(commented, "b"), Is.True);
            }
        }

        /// <summary>署名した XML の DigestValue（1 つ目）</summary>
        /// <param name="signed">署名した XML</param>
        /// <returns>DigestValue の文字列</returns>
        private static string DigestValueOf(string signed)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(signed);
            return doc.GetElementsByTagName("DigestValue", "http://www.w3.org/2000/09/xmldsig#")[0].InnerText;
        }

        /// <summary>
        /// **参照が 2 つある署名は、どちらも正しくても false**（xml-crypto の GHSA-9p8x-f768-wp2g：参照が複数あると、署名していない要素を
        /// 署名したと取り違える。goxmldsig の GHSA-479m-364c-43vc：同じ ID を指す参照の、最後の 1 つを使う）。
        /// 対照として、.NET の SignedXml.CheckSignature は、この署名を通すことも見る（断るのは部品）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 5.4.2（署名は、署名する要素の根の ID への同じ文書の参照を 1 つだけ持つ）")]
        [Basis("設計：SignedXml2.Verify の注記（署名の付け替え対策）（署名が、検証する要素ちょうど 1 つ（#referenceId）を指していること）")]
        [Basis("#879（GHSA-9p8x-f768-wp2g・GHSA-479m-364c-43vc：参照が複数ある署名で、署名した要素を取り違える）")]
        public void TwoReferences_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string signed = SignCustom(Xml,
                    sx =>
                    {
                        sx.SigningKey = rsa;
                        sx.AddReference(EnvelopedReference("#b"));
                        sx.AddReference(EnvelopedReference("#a"));
                    },
                    sx => sx.ComputeSignature());

                Assert.That(new SignedXml2(rsa).Verify(signed, "b"), Is.False);
                Assert.That(new SignedXml2(rsa).Verify(signed, "b", Sha2), Is.False);

                // 対照：.NET の SignedXml は、2 つの参照とも正しければ通す
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(signed);
                System.Security.Cryptography.Xml.SignedXml control = new System.Security.Cryptography.Xml.SignedXml(doc);
                control.LoadXml((XmlElement)doc.GetElementsByTagName("Signature", "http://www.w3.org/2000/09/xmldsig#")[0]);
                Assert.That(control.CheckSignature(rsa), Is.True, "対照：.NET の SignedXml");
            }
        }

        /// <summary>
        /// **根の要素が 2 つある文字列は、読めない XML として false**（passport-saml・node-saml の GHSA-m974-647v-whv7：
        /// 署名を確かめる根と、値を読む根が分かれる）。署名した文書の前にも後ろにも、別の根を足してみる。
        /// </summary>
        [Test]
        [Basis("XML 1.0 2.1（整形式の文書は、根の要素をちょうど 1 つ持つ。document ::= prolog element Misc*）")]
        [Basis("設計：SignedXml2.Verify の remarks（読めない XML は false。#770）")]
        [Basis("#879（GHSA-m974-647v-whv7：根の要素が 2 つある文書で、署名を確かめる根と値を読む根が分かれる）")]
        public void TwoRoots_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;
                string evil = "<xml><a ID=\"x\"><b ID=\"y\"><c>evil</c></b></a></xml>";

                foreach (string twoRoots in new[] { evil + signed, signed + evil })
                {
                    bool result = true;
                    Assert.That(() => result = sx.Verify(twoRoots, "b"), Throws.Nothing);
                    Assert.That(result, Is.False);
                }
            }
        }

        /// <summary>
        /// **参照に変換を大量に足した文書も、すぐに false**（passport-saml の GHSA-5379-r78w-42h2：変換の数に上限が無く、
        /// 署名した要素の変換の処理で資源を使わせる）。変換を足すと SignedInfo が変わるので、署名の鍵を持たない者は、
        /// 変換を実行させる前に断られる（.NET の SignedXml は、参照のダイジェストより先に SignedInfo の署名を確かめる。変換のオブジェクトを作る（読み込む）のは、その前）。
        /// </summary>
        [Test]
        [Basis("#879（GHSA-5379-r78w-42h2：署名した要素の参照に、上限なしに変換を付けられる）")]
        [Observation(".NET の SignedXml.CheckSignature が、参照の変換を実行する前に SignedInfo の署名を確かめることを写した（かかる時間の上限は、部品の約束ではない）")]
        public void ManyTransforms_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                SignedXml2 sx = new SignedXml2(rsa);
                string signed = sx.Create(Xml, "b").OuterXml;

                StringBuilder many = new StringBuilder("<Transforms>");
                for (int i = 0; i < 5000; i++)
                {
                    many.Append("<Transform Algorithm=\"").Append(ExcC14N).Append("\" />");
                }
                string attack = signed.Replace("<Transforms>", many.ToString());
                Assert.That(attack.Length, Is.GreaterThan(signed.Length + 5000 * 40));

                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                bool result = true;
                Assert.That(() => result = sx.Verify(attack, "b"), Throws.Nothing);
                watch.Stop();

                Assert.That(result, Is.False);
                Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
            }
        }

        #endregion

        #region XML Signature Best Practices（#875）

        /// <summary>
        /// **XSLT の変換を持つ署名は、信頼する鍵で正しく署名されていても false**（XML Signature Best Practices の Best Practice 3：
        /// XSLT の変換は、資源を使い果たさせ、拡張で任意のコードを動かしうる）。部品は変換を限らず、.NET の SignedXml の既定の一覧
        /// （C14N・enveloped・base64 など。XSLT・XPath は無い）に任せている。
        /// 対照として、同じ鍵で、XSLT を使わずに署名した文書は true であることも見る。
        /// </summary>
        [Test]
        [Basis("#875（XML Signature Best Practices（W3C Note。2013-04-11）の Best Practice 3：XSLT の変換を避ける）")]
        [Observation("false になるのは、.NET の SignedXml.CheckSignature が、既定の一覧に無い変換（XSLT）を持つ参照を断るため（部品は変換を限らない）。.NET の既定が変わると落ちる")]
        public void XsltTransform_False()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                XmlDocument stylesheet = new XmlDocument();
                stylesheet.LoadXml(
                    "<xsl:stylesheet version=\"1.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">"
                    + "<xsl:template match=\"@*|node()\"><xsl:copy><xsl:apply-templates select=\"@*|node()\" /></xsl:copy></xsl:template>"
                    + "</xsl:stylesheet>");

                string signed = SignCustom(Xml,
                    sx =>
                    {
                        sx.SigningKey = rsa;
                        System.Security.Cryptography.Xml.Reference reference = EnvelopedReference("#b");
                        System.Security.Cryptography.Xml.XmlDsigXsltTransform xslt = new System.Security.Cryptography.Xml.XmlDsigXsltTransform();
                        xslt.LoadInnerXml(stylesheet.ChildNodes);
                        reference.AddTransform(xslt);
                        sx.AddReference(reference);
                    },
                    sx => sx.ComputeSignature());

                Assert.That(signed, Does.Contain("http://www.w3.org/TR/1999/REC-xslt-19991116"), "XSLT の変換を持つ");
                Assert.That(new SignedXml2(rsa).Verify(signed, "b"), Is.False, "XSLT の変換");
                Assert.That(new SignedXml2(rsa).Verify(signed, "b", Sha2), Is.False, "XSLT の変換（方式を限る版）");

                // 対照：同じ鍵で、XSLT を使わずに署名した文書は通る
                string plain = SignCustom(Xml,
                    sx =>
                    {
                        sx.SigningKey = rsa;
                        sx.AddReference(EnvelopedReference("#b"));
                    },
                    sx => sx.ComputeSignature());
                Assert.That(new SignedXml2(rsa).Verify(plain, "b"), Is.True, "対照：XSLT を使わない");
            }
        }

        #endregion
    }
}
