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
//* クラス名        ：UriOperatorTests
//* クラス日本語名  ：UriOperator と LogSanitizer の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634）
//*  2026/10/22  玄人 幸道         LogSanitizer の名前空間の変更（Public.Log）に追随した
//*  2026/10/22  玄人 幸道         htu の比較のテストを DPoPProofTests へ移し（比較を DPoPProof へ移したため）、
//*                                GetUrlWithoutQueryAndFragment（WithoutQuery を改名）と、
//*                                StringExtractor から移した GetParameterFromQueryString のテストを足した
//*  2026/10/22  玄人 幸道         GetUrlWithoutQueryAndFragment が http / https 以外を空文字にすること（file:// を含む）のケースを足した
//*  2026/12/02  玄人 幸道         TryCreateAbsoluteUri のテストと、寄せた IsHttpsOrLoopback・GetUrlWithoutQueryAndFragment の、
//*                                結果が変わる入力のケースを足した（#728。Linux でも回る）
//*  2026/12/11  玄人 幸道         GetParameterFromQueryString が名前の一致で探すようになったので、後方の一致・空の値・素片・
//*                                クエリ文字列だけ・null・記号を含む名前のケースを足した
//*  2027/01/01  玄人 幸道         ユーザ情報（@ の前）にループバックの名前を書いた http の URL を、ループバックとしないことのテストを足した（#878）
//**********************************************************************************

using System;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Log;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Str
{
    /// <summary>UriOperator（URL の判定・抽出）と LogSanitizer（ログに出す値の衛生）の単体テスト</summary>
    [TestFixture]
    public class UriOperatorTests
    {
        /// <summary>QueryString の先頭・途中・末尾のパラメタ値を取り出す。無ければ空文字。デコードしない。</summary>
        [TestCase("a", "http://x/y?a=1&b=2&c=3", ExpectedResult = "1")]
        [TestCase("b", "http://x/y?a=1&b=2&c=3", ExpectedResult = "2")]
        [TestCase("c", "http://x/y?a=1&b=2&c=3", ExpectedResult = "3")]
        [TestCase("d", "http://x/y?a=1&b=2&c=3", ExpectedResult = "")]
        [TestCase("code", "https://x/cb?code=abc%2Fdef&state=xyz", ExpectedResult = "abc%2Fdef")]
        public string GetParameterFromQueryString(string paramName, string rawUrl)
        {
            return UriOperator.GetParameterFromQueryString(paramName, rawUrl);
        }

        /// <summary>
        /// 「?」「&amp;」「#」で区切った「名前=値」の、名前の一致で探す。
        /// 以前は部分文字列で探しており、後方の一致する別の名前に当たる・空の値で続く文字列を返す・素片が付く、の誤りがあった。
        /// </summary>
        [TestCase("state", "https://x/cb?xstate=1&state=2", ExpectedResult = "2", TestName = "GetParameterFromQueryString_後方の一致する別の名前に当たらない")]
        [TestCase("state", "https://x/cb?xstate=1", ExpectedResult = "", TestName = "GetParameterFromQueryString_後方の一致だけなら無し")]
        [TestCase("state", "https://x/cb?state=&a=b", ExpectedResult = "", TestName = "GetParameterFromQueryString_空の値は空文字")]
        [TestCase("state", "https://x/cb?a=b&state=", ExpectedResult = "", TestName = "GetParameterFromQueryString_末尾の空の値は空文字")]
        [TestCase("code", "https://x/cb?code=abc#frag", ExpectedResult = "abc", TestName = "GetParameterFromQueryString_素片を値に含めない")]
        [TestCase("access_token", "https://x/cb#access_token=t&state=s", ExpectedResult = "t", TestName = "GetParameterFromQueryString_素片の中の値")]
        [TestCase("b", "a=1&b=2", ExpectedResult = "2", TestName = "GetParameterFromQueryString_クエリ文字列だけ")]
        [TestCase("a", "?a=1&a=2", ExpectedResult = "1", TestName = "GetParameterFromQueryString_同じ名前は最初のもの")]
        [TestCase("a", "?b=x=y&a=1=2", ExpectedResult = "1=2", TestName = "GetParameterFromQueryString_値の中の等号")]
        [TestCase("a(", "?a(=1", ExpectedResult = "1", TestName = "GetParameterFromQueryString_記号を含む名前")]
        [TestCase("A", "?a=1", ExpectedResult = "", TestName = "GetParameterFromQueryString_名前の大文字小文字を区別する")]
        [TestCase("a", null, ExpectedResult = "", TestName = "GetParameterFromQueryString_URLがnull")]
        [TestCase("", "?a=1", ExpectedResult = "", TestName = "GetParameterFromQueryString_名前が空")]
        [Basis("設計：UriOperator.GetParameterFromQueryString の remarks（「?」「&」「#」で区切った「名前=値」の名前の一致）")]
        public string GetParameterFromQueryString_MatchesWholeName(string paramName, string rawUrl)
        {
            return UriOperator.GetParameterFromQueryString(paramName, rawUrl);
        }

        /// <summary>
        /// クエリと素片を落とす。末尾の "/"・パスの大文字小文字はそのまま。既定のポートは省き、スキームとホストは小文字。
        /// 絶対 URL でなければ空文字。
        /// </summary>
        [TestCase("https://a.example.com/p/?q=1#f", ExpectedResult = "https://a.example.com/p/")]
        [TestCase("https://a.example.com/p#f", ExpectedResult = "https://a.example.com/p")]
        [TestCase("HTTPS://A.EXAMPLE.COM:443/P", ExpectedResult = "https://a.example.com/P")]
        [TestCase("http://a.example.com:8080/p?q", ExpectedResult = "http://a.example.com:8080/p")]
        [TestCase("/p?q", ExpectedResult = "")]
        [TestCase("file:///p?q", ExpectedResult = "")]
        [TestCase("ftp://a.example.com/p?q", ExpectedResult = "")]
        [TestCase("", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = "")]
        [TestCase("//a.example.com/p?q", ExpectedResult = "")]
        [TestCase("https://a.example.com/日本?q", ExpectedResult = "")]
        [TestCase("https://a.example.com/%E6%97%A5%E6%9C%AC?q", ExpectedResult = "https://a.example.com/%E6%97%A5%E6%9C%AC")]
        [TestCase("https://a.example.com/a b", ExpectedResult = "")]
        [TestCase("https://a.example.com/p?x=a|b&y=日本 c", ExpectedResult = "https://a.example.com/p")]
        [TestCase("https://a.example.com/p#a|b", ExpectedResult = "https://a.example.com/p")]
        [TestCase("https://a.example.com/a|b?x", ExpectedResult = "")]
        [TestCase("/p?https://a.example.com/", ExpectedResult = "")]
        public string GetUrlWithoutQueryAndFragment(string url)
        {
            return UriOperator.GetUrlWithoutQueryAndFragment(url);
        }

        /// <summary>
        /// ユーザ情報（@ の前）にループバックの名前を書いても、ホストが別なら、http はループバックとしない（ホストは Uri で読む）。#878
        /// </summary>
        [TestCase("http://localhost:80@evil.example/cb")]
        [TestCase("http://127.0.0.1@evil.example/jwks")]
        [TestCase("http://localhost@evil.example:80/jwks")]
        [Basis("RFC 3986 3.2（authority の @ の前はユーザ情報で、ホストは @ の後）")]
        [Basis("RFC 8252 7.3（ループバックの http を許すのは、ホストがループバックのとき）")]
        [Basis("#878（GHSA-jj7h-c3hg-m23x：文字列の前方一致で、ユーザ情報のループバックを通す）")]
        public void IsHttpsOrLoopback_UserInfoIsNotHost(string url)
        {
            Assert.That(UriOperator.IsHttpsOrLoopback(url), Is.False);
        }

        /// <summary>https は可。http はループバックだけ可。</summary>
        [TestCase("https://idp.example.com/jwks", true)]
        [TestCase("http://localhost:5000/jwks", true)]
        [TestCase("http://127.0.0.1/jwks", true)]
        [TestCase("http://[::1]/jwks", true)]
        [TestCase("http://idp.example.com/jwks", false)]
        [TestCase("ftp://idp.example.com/jwks", false)]
        [TestCase("not a url", false)]
        [TestCase(null, false)]
        [TestCase("/jwks", false)]
        [TestCase("//idp.example.com/jwks", false)]
        [TestCase("HTTPS://IDP.EXAMPLE.COM/jwks", true)]
        [TestCase("https://idp.example.com/日本", false)]
        [TestCase("https://idp.example.com/%E6%97%A5%E6%9C%AC", true)]
        [TestCase("https://idp.example.com/a|b", false)]
        public void IsHttpsOrLoopback(string url, bool expected)
        {
            Assert.That(UriOperator.IsHttpsOrLoopback(url), Is.EqualTo(expected));
        }

        /// <summary>
        /// TryCreateAbsoluteUri：OS・TFM によらず、書かれたとおりの絶対 URI だけを受ける（#728）。
        /// Uri.TryCreate だけでは、Unix で "/" で始まるパスが file:// の絶対 URI になり、"//host"・"C:/x" は Windows でも file になる。
        /// このテストは net48・net10.0 と、Linux（2_RunAllTests.ps1 -Linux）で回り、同じ結果になることを確かめる。
        /// </summary>
        [Basis("RFC 3986 3（URI = scheme \":\" hier-part …）・4.2（\"/\" で始まる値は absolute-path reference、\"//\" は network-path reference。どちらも相対参照）")]
        [Basis("RFC 3986 2（URI は ASCII の限られた文字。空白・非 ASCII は符号化する）")]
        [Basis("設計：UriOperator.TryCreateAbsoluteUri の remarks（file のスキームは断る。\"C:/x\" は RFC の上ではスキーム c の URI だが、Windows では file として読まれる）")]
        [Basis("#728")]
        [TestCase("https://op.example.com/authorize?x=1#f", true, "https")]
        [TestCase("http://localhost:5000/cb", true, "http")]
        [TestCase("https://op.example.com/%E6%97%A5%E6%9C%AC", true, "https")]
        [TestCase("com.example.app:/cb", true, "com.example.app")]
        [TestCase("/authorize", false, null)]
        [TestCase("//op.example.com/authorize", false, null)]
        [TestCase("C:/x", false, null)]
        [TestCase("file:///etc/passwd", false, null)]
        [TestCase("relative/cb", false, null)]
        [TestCase("https://op.example.com/日本", false, null)]
        [TestCase("https://op.example.com/a b", false, null)]
        [TestCase("https://op.example.com/a|b", false, null)]
        [TestCase(" https://op.example.com/", false, null)]
        [TestCase("", false, null)]
        [TestCase(null, false, null)]
        public void TryCreateAbsoluteUri(string value, bool expected, string expectedScheme)
        {
            Assert.That(UriOperator.TryCreateAbsoluteUri(value, out Uri uri), Is.EqualTo(expected), value);

            if (expected)
            {
                Assert.That(uri.Scheme, Is.EqualTo(expectedScheme));
            }
            else
            {
                Assert.That(uri, Is.Null);
            }
        }

        /// <summary>TryCreateAbsoluteUri：スキームを渡せば、そのどれかに限る（大文字小文字は区別しない。#728）。</summary>
        [Test]
        [Basis("RFC 3986 3.1（スキームは大文字小文字を区別しない）")]
        [Basis("設計：UriOperator.TryCreateAbsoluteUri の param（schemes を渡せば、そのどれか）")]
        [Basis("#728")]
        public void TryCreateAbsoluteUri_Schemes()
        {
            Uri uri;
            Assert.That(UriOperator.TryCreateAbsoluteUri("https://op.example.com/", out uri, "https", "http"), Is.True);
            Assert.That(UriOperator.TryCreateAbsoluteUri("HTTPS://op.example.com/", out uri, "https"), Is.True);
            Assert.That(UriOperator.TryCreateAbsoluteUri("https://op.example.com/", out uri, "HTTPS"), Is.True);
            Assert.That(UriOperator.TryCreateAbsoluteUri("ftp://op.example.com/", out uri, "https", "http"), Is.False);
            Assert.That(uri, Is.Null);
            Assert.That(UriOperator.TryCreateAbsoluteUri("com.example.app:/cb", out uri, "https"), Is.False);

            // file は、渡しても受けない
            Assert.That(UriOperator.TryCreateAbsoluteUri("file:///etc/passwd", out uri, "file"), Is.False);

            // 空の配列・null は、file 以外のすべて
            Assert.That(UriOperator.TryCreateAbsoluteUri("ftp://op.example.com/", out uri, new string[0]), Is.True);
            Assert.That(UriOperator.TryCreateAbsoluteUri("ftp://op.example.com/", out uri, (string[])null), Is.True);
        }

        /// <summary>LogSanitizer.Sanitize：改行を落とし、長さを切る。空は "(empty)"。</summary>
        [Test]
        public void LogSanitizer_Sanitize()
        {
            Assert.That(LogSanitizer.Sanitize("a\r\nb\nc"), Is.EqualTo("a  b c"));
            Assert.That(LogSanitizer.Sanitize(new string('x', 70)), Is.EqualTo(new string('x', 64) + "..."));
            Assert.That(LogSanitizer.Sanitize(new string('x', 64)), Is.EqualTo(new string('x', 64)));
            Assert.That(LogSanitizer.Sanitize("abcdef", 3), Is.EqualTo("abc..."));
            Assert.That(LogSanitizer.Sanitize(null), Is.EqualTo("(empty)"));
            Assert.That(LogSanitizer.Sanitize(""), Is.EqualTo("(empty)"));
        }

        /// <summary>LogSanitizer.Describe：値を出さず、空か長さだけを出す。</summary>
        [Test]
        public void LogSanitizer_Describe()
        {
            Assert.That(LogSanitizer.Describe("secret-state"), Is.EqualTo("len=12"));
            Assert.That(LogSanitizer.Describe(null), Is.EqualTo("(empty)"));
        }
    }
}
