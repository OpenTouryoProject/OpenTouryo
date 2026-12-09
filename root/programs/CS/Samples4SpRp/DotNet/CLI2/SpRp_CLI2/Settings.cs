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
//* クラス名        ：Settings
//* クラス日本語名  ：SpRp サンプル（CLI2）の設定（appsettings.json）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//*  2026/12/09  玄人 幸道         IdP の issuer を、環境変数 SpRp__Authority で差し替えられるようにした（#762）
//**********************************************************************************

using System;
using System.IO;
using System.Text.Json;

namespace SpRp_CLI2
{
    /// <summary>
    /// SpRp サンプル（CLI2）の設定（#762）。実行ファイルの隣の appsettings.json の SpRp の節を読む。
    /// </summary>
    /// <remarks>
    /// **client_id・戻り先は、IdP の登録（Samples4SpRp/container/Stub/Samples4SpRp.stub.json の SpRp_CLI2）と 1 文字も違ってはならない。**
    /// **IdP の issuer だけは、環境変数 SpRp__Authority で差し替えられる**（ASP.NET Core の構成と同じ名前。E2E の CliLoginE2E.ps1 -Idp KCK が使う）。
    /// </remarks>
    public sealed class Settings
    {
        /// <summary>IdP の issuer（Discovery はこの下の /.well-known/openid-configuration）</summary>
        public string Authority { get; set; }

        /// <summary>client_id（秘密を持たない）</summary>
        public string ClientId { get; set; }

        /// <summary>認可コードの戻り先（ループバック。この CLI が待ち受ける）</summary>
        public string RedirectUri { get; set; }

        /// <summary>スコープ</summary>
        public string Scope { get; set; }

        /// <summary>appsettings.json から読む</summary>
        public static Settings Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            Settings s = doc.RootElement.GetProperty("SpRp").Deserialize<Settings>();

            // 環境変数があれば、IdP の issuer を差し替える（Keycloak など、スタブ以外の IdP で動かすとき）
            string authority = Environment.GetEnvironmentVariable("SpRp__Authority");
            if (!string.IsNullOrEmpty(authority)) { s.Authority = authority; }
            return s;
        }
    }
}
