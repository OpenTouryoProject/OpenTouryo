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
//* クラス名        ：XmlAttackPayloads, LoopbackListener
//* クラス日本語名  ：XML への攻撃（XXE・XML 爆弾）の入力と、外へ取りに行ったかを数えるリスナ（#753）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/10  玄人 幸道         新規作成（#753）
//**********************************************************************************

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace TestCommon
{
    /// <summary>
    /// 外へ取りに行ったか（XXE で、外部の実体・DTD を読みに来たか）を数えるリスナ（#753）
    /// </summary>
    /// <remarks>
    /// ループバックの空いているポートで TCP を待ち、接続の数を数える（HTTP の応答は最小限を返す）。
    /// HttpListener は Windows で URL の予約が要ることがあるので、TcpListener にした。
    /// </remarks>
    public sealed class LoopbackListener : IDisposable
    {
        /// <summary>TcpListener</summary>
        private readonly TcpListener _listener;

        /// <summary>接続の数</summary>
        private int _hits = 0;

        /// <summary>待ち始める</summary>
        public LoopbackListener()
        {
            this._listener = new TcpListener(IPAddress.Loopback, 0);
            this._listener.Start();
            this.Url = "http://127.0.0.1:" + ((IPEndPoint)this._listener.LocalEndpoint).Port + "/";

            Thread t = new Thread(this.Accept);
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>このリスナの URL（末尾は /）</summary>
        public string Url { get; private set; }

        /// <summary>接続の数（外へ取りに行った回数）</summary>
        public int Hits { get { return Volatile.Read(ref this._hits); } }

        /// <summary>接続を受け、数え、空の DTD を返す</summary>
        private void Accept()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = this._listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    return; // 止めた
                }

                Interlocked.Increment(ref this._hits);

                try
                {
                    using (client)
                    {
                        byte[] res = Encoding.ASCII.GetBytes(
                            "HTTP/1.0 200 OK\r\nContent-Type: application/xml-dtd\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        client.GetStream().Write(res, 0, res.Length);
                    }
                }
                catch (Exception)
                {
                    // 数えられれば足りる
                }
            }
        }

        /// <summary>止める</summary>
        public void Dispose()
        {
            this._listener.Stop();
        }
    }

    /// <summary>XML への攻撃（XXE・XML 爆弾）の入力を作る（#753）</summary>
    /// <remarks>
    /// どれも、正しい XML の文書（root 要素の文字列）の前に DOCTYPE を足す。
    /// 実体の参照（&amp;e; など）を本文のどこに置くかは、呼び出し側が placeholder を置き換えて決める。
    /// </remarks>
    public static class XmlAttackPayloads
    {
        /// <summary>本文に置く実体の参照の目印（呼び出し側が、この文字列を置いた所に参照が入る）</summary>
        public const string Placeholder = "{ENTITY}";

        /// <summary>DOCTYPE の名前（root 要素の修飾名）を、文書の先頭の要素から取る</summary>
        private static string RootName(string xml)
        {
            int start = xml.IndexOf('<');
            while (xml[start + 1] == '?' || xml[start + 1] == '!')
            {
                start = xml.IndexOf('<', start + 1);
            }

            int end = start + 1;
            while (end < xml.Length && !char.IsWhiteSpace(xml[end]) && xml[end] != '>' && xml[end] != '/')
            {
                end++;
            }

            return xml.Substring(start + 1, end - start - 1);
        }

        /// <summary>DOCTYPE を、文書の先頭の要素の前に入れる（XML 宣言があればその後ろ）</summary>
        private static string WithDoctype(string xml, string internalSubset, string external = "")
        {
            string doctype = "<!DOCTYPE " + RootName(xml) + external
                + (string.IsNullOrEmpty(internalSubset) ? "" : " [" + internalSubset + "]") + ">";

            int start = xml.IndexOf('<');
            if (xml.Substring(start).StartsWith("<?xml", StringComparison.Ordinal))
            {
                start = xml.IndexOf("?>", start, StringComparison.Ordinal) + 2;
            }

            return xml.Substring(0, start) + doctype + xml.Substring(start);
        }

        /// <summary>外部の一般実体（URL）を定義し、Placeholder の所で参照する（CWE-611）</summary>
        /// <param name="xml">Placeholder を含む XML</param>
        /// <param name="url">取りに行かせる URL</param>
        public static string ExternalEntity(string xml, string url)
        {
            return WithDoctype(xml.Replace(Placeholder, "&xxe;"), "<!ENTITY xxe SYSTEM \"" + url + "\">");
        }

        /// <summary>外部の DTD（URL）を参照する（CWE-611）。Placeholder は消す</summary>
        public static string ExternalDtd(string xml, string url)
        {
            return WithDoctype(xml.Replace(Placeholder, ""), "", " SYSTEM \"" + url + "\"");
        }

        /// <summary>外部のパラメタ実体（URL）を定義して、DTD の中で参照する（CWE-611）。Placeholder は消す</summary>
        public static string ExternalParameterEntity(string xml, string url)
        {
            return WithDoctype(xml.Replace(Placeholder, ""), "<!ENTITY % xxe SYSTEM \"" + url + "\"> %xxe;");
        }

        /// <summary>実体の展開を重ねる（10 倍を 9 段。展開すると 10 億文字。Billion Laughs。CWE-776）</summary>
        public static string BillionLaughs(string xml)
        {
            StringBuilder sb = new StringBuilder("<!ENTITY lol0 \"lollollollol\">");
            for (int i = 1; i <= 9; i++)
            {
                sb.Append("<!ENTITY lol").Append(i).Append(" \"");
                for (int j = 0; j < 10; j++) sb.Append("&lol").Append(i - 1).Append(';');
                sb.Append("\">");
            }

            return WithDoctype(xml.Replace(Placeholder, "&lol9;"), sb.ToString());
        }

        /// <summary>大きな実体を何度も参照する（50,000 文字 × 2,000 回。Quadratic Blowup。CWE-776）</summary>
        public static string QuadraticBlowup(string xml)
        {
            StringBuilder refs = new StringBuilder();
            for (int i = 0; i < 2000; i++) refs.Append("&big;");

            return WithDoctype(xml.Replace(Placeholder, refs.ToString()),
                "<!ENTITY big \"" + new string('a', 50000) + "\">");
        }

        /// <summary>読まれては困る内容を書いた一時ファイルを作り、その file: の URL を返す（ローカルのファイルを読む XXE）</summary>
        /// <param name="secret">ファイルに書く文字列</param>
        /// <param name="path">作ったファイルのパス（後で消す）</param>
        public static string SecretFileUrl(string secret, out string path)
        {
            path = Path.Combine(Path.GetTempPath(), "xxe_" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(path, secret);
            return new Uri(path).AbsoluteUri;
        }
    }
}
