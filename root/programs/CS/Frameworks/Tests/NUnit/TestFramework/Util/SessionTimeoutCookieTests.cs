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
//* クラス名        ：SessionTimeoutCookieTests
//* クラス日本語名  ：セッションタイムアウト検出用Cookieの Path・Secure 属性の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/18  玄人 幸道         新規作成（#831）
//**********************************************************************************

using System.Reflection;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Util;

namespace TestFramework.Util
{
    /// <summary>セッションタイムアウト検出用Cookieの Path・Secure 属性の単体テスト（#831）</summary>
    /// <remarks>
    /// FxCmnFunction の作る口・消す口（net48・net10.0）は、要求（HttpContext）が要るので、
    /// 属性を決める private のメソッド（GetSessionTimeoutCookieAttributes）を、リフレクションで呼んで確かめる。
    /// 4 つの口は、どれもこのメソッドを通す。
    /// </remarks>
    [TestFixture]
    public class SessionTimeoutCookieTests
    {
        /// <summary>GetSessionTimeoutCookieAttributes を呼ぶ</summary>
        private static void Attributes(string cookieName, string applicationPath, bool isSecureRequest,
            out string path, out bool secure)
        {
            MethodInfo m = typeof(FxCmnFunction).GetMethod("GetSessionTimeoutCookieAttributes",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(m, Is.Not.Null);

            object[] args = new object[] { cookieName, applicationPath, isSecureRequest, null, null };
            m.Invoke(null, args);
            path = (string)args[3];
            secure = (bool)args[4];
        }

        /// <summary>__Host- で始まる名前は、アプリのパス・要求のスキームによらず Path=/、Secure。大文字・小文字は区別しない。</summary>
        [TestCase("__Host-SessionTimeOut", "/WebForms_Sample", false)]
        [TestCase("__Host-app1_SessionTimeOut", "/MultiPurposeAuthSite", true)]
        [TestCase("__Host-SessionTimeOut", "/", false)]
        [TestCase("__Host-SessionTimeOut", "", false)]
        [TestCase("__host-SessionTimeOut", "/WebForms_Sample", false)]
        [TestCase("__HOST-SessionTimeOut", "/WebForms_Sample", false)]
        [Basis("RFC 6265bis 4.1.3.2（__Host- の Cookie は Secure を持ち、Path=/ で、Domain を持たない）")]
        [Basis("設計：FxCmnFunction.GetSessionTimeoutCookieAttributes の remarks（接頭辞は大文字・小文字を区別せずに見る）")]
        [Basis("#831")]
        public void HostPrefix_RootPathAndSecure(string cookieName, string applicationPath, bool isSecureRequest)
        {
            string path;
            bool secure;
            Attributes(cookieName, applicationPath, isSecureRequest, out path, out secure);
            Assert.That(path, Is.EqualTo("/"));
            Assert.That(secure, Is.True);
        }

        /// <summary>__Secure- で始まる名前は、要求のスキームによらず Secure。Path はアプリのパスのまま。</summary>
        [TestCase("__Secure-SessionTimeOut", "/WebForms_Sample", false, "/WebForms_Sample/")]
        [TestCase("__Secure-SessionTimeOut", "/WebForms_Sample", true, "/WebForms_Sample/")]
        [TestCase("__secure-SessionTimeOut", "", false, "/")]
        [TestCase("__Secure-SessionTimeOut", "/", false, "/")]
        [Basis("RFC 6265bis 4.1.3.1（__Secure- の Cookie は Secure を持つ）")]
        [Basis("#831")]
        public void SecurePrefix_Secure(string cookieName, string applicationPath, bool isSecureRequest, string expectedPath)
        {
            string path;
            bool secure;
            Attributes(cookieName, applicationPath, isSecureRequest, out path, out secure);
            Assert.That(path, Is.EqualTo(expectedPath));
            Assert.That(secure, Is.True);
        }

        /// <summary>
        /// 接頭辞が無い・ほかの接頭辞の名前は、従来どおり：Path はアプリのパス（「/」・空なら「/」）、Secure は要求のスキーム。
        /// 名前の途中の __Host- は接頭辞ではない。
        /// </summary>
        [TestCase("SessionTimeOut", "/WebForms_Sample", false, "/WebForms_Sample/", false)]
        [TestCase("SessionTimeOut", "/WebForms_Sample", true, "/WebForms_Sample/", true)]
        [TestCase("SessionTimeOut", "/", false, "/", false)]
        [TestCase("SessionTimeOut", "", true, "/", true)]
        [TestCase("SessionTimeOut", null, false, "/", false)]
        [TestCase("app1_SessionTimeOut", "/a/b", false, "/a/b/", false)]
        [TestCase("app1___Host-SessionTimeOut", "/a", false, "/a/", false)]
        [TestCase("_Host-SessionTimeOut", "/a", false, "/a/", false)]
        [TestCase("__Host_SessionTimeOut", "/a", false, "/a/", false)]
        [Basis("設計：FxCmnFunction.GetSessionTimeoutCookieAttributes の remarks（それ以外は、Path はアプリのパス、Secure は要求のスキーム。従来どおり）")]
        [Basis("#831")]
        public void NoPrefix_Unchanged(string cookieName, string applicationPath, bool isSecureRequest,
            string expectedPath, bool expectedSecure)
        {
            string path;
            bool secure;
            Attributes(cookieName, applicationPath, isSecureRequest, out path, out secure);
            Assert.That(path, Is.EqualTo(expectedPath));
            Assert.That(secure, Is.EqualTo(expectedSecure));
        }
    }
}
