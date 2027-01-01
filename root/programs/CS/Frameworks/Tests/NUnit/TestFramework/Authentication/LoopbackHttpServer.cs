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
//* クラス名        ：LoopbackHttpServer
//* クラス日本語名  ：ループバックで HTTP を待ち、決めた応答を返す小さなサーバ（受けた要求を記録する）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/01  玄人 幸道         新規作成（FetchRedirectTests の中から切り出し、要求の本文・ヘッダも記録するようにした。#889）
//**********************************************************************************

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace TestFramework.Authentication
{
    /// <summary>ループバックで HTTP を待ち、決めた応答を返す小さなサーバ（受けた要求を記録する）</summary>
    /// <remarks>
    /// 本物の HttpClientHandler が、3xx の転送をどう辿るか（辿るか・本文を送り直すか・ヘッダを外すか）を確かめるのに使う（#888・#889）。
    /// HttpListener は Windows で URL の予約が要ることがあるので、TcpListener にした（TestCommon.LoopbackListener と同じ）。
    /// 1 つの接続で 1 つの要求を受け、応答を返して切る（Connection: close）。
    /// </remarks>
    internal sealed class LoopbackHttpServer : IDisposable
    {
        /// <summary>受けた要求</summary>
        internal sealed class Request
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Body;
        }

        private readonly TcpListener _listener;
        private readonly Func<Request, string> _respond;

        /// <summary>受けた要求（受けた順）</summary>
        public readonly ConcurrentQueue<Request> Requests = new ConcurrentQueue<Request>();

        /// <summary>待ち始める</summary>
        /// <param name="respond">要求から、応答（状態行からの HTTP の応答の全体）を作る</param>
        public LoopbackHttpServer(Func<Request, string> respond)
        {
            this._respond = respond;
            this._listener = new TcpListener(IPAddress.Loopback, 0);
            this._listener.Start();
            this.BaseUrl = "http://127.0.0.1:" + ((IPEndPoint)this._listener.LocalEndpoint).Port;

            Thread t = new Thread(this.Accept);
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>このサーバの URL（末尾の / は無い）</summary>
        public string BaseUrl { get; private set; }

        /// <summary>そのパスの要求を受けたか</summary>
        public bool Received(string path)
        {
            foreach (Request r in this.Requests)
            {
                if (r.Path == path)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>200 の応答（本文は JSON）</summary>
        public static string Ok(string json)
        {
            return "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.UTF8.GetByteCount(json)
                + "\r\nConnection: close\r\n\r\n" + json;
        }

        /// <summary>状態コードと Location だけの応答（3xx の転送・4xx）</summary>
        public static string Status(int status, string location)
        {
            return "HTTP/1.1 " + status + " Status\r\n"
                + (location == null ? "" : "Location: " + location + "\r\n")
                + "Content-Length: 0\r\nConnection: close\r\n\r\n";
        }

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

                try
                {
                    using (client)
                    {
                        NetworkStream stream = client.GetStream();
                        Request req = LoopbackHttpServer.Read(stream);
                        this.Requests.Enqueue(req);

                        byte[] res = Encoding.UTF8.GetBytes(this._respond(req));
                        stream.Write(res, 0, res.Length);
                    }
                }
                catch (Exception)
                {
                    // 相手が切った
                }
            }
        }

        /// <summary>要求行・ヘッダ（空行まで）・本文（Content-Length の分）を読む</summary>
        private static Request Read(NetworkStream stream)
        {
            List<byte> head = new List<byte>();
            int b;
            while ((b = stream.ReadByte()) != -1)
            {
                head.Add((byte)b);
                int n = head.Count;
                if (n >= 4 && head[n - 4] == '\r' && head[n - 3] == '\n' && head[n - 2] == '\r' && head[n - 1] == '\n')
                {
                    break;
                }
            }

            string[] lines = Encoding.ASCII.GetString(head.ToArray()).Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');

            Request req = new Request
            {
                Method = (first.Length >= 1) ? first[0] : "",
                Path = (first.Length >= 2) ? first[1] : "",
            };

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                {
                    req.Headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
                }
            }

            int length = 0;
            string value;
            if (req.Headers.TryGetValue("Content-Length", out value))
            {
                int.TryParse(value, out length);
            }

            byte[] body = new byte[length];
            int got = 0;
            while (got < length)
            {
                int read = stream.Read(body, got, length - got);
                if (read <= 0)
                {
                    break;
                }
                got += read;
            }

            req.Body = Encoding.UTF8.GetString(body, 0, got);
            return req;
        }

        /// <summary>止める</summary>
        public void Dispose()
        {
            this._listener.Stop();
        }
    }
}
