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
//* クラス名        ：Program
//* クラス日本語名  ：SpRp サンプル（Blazor2）の起動。Blazor WebAssembly 標準の認証（OIDC）の構成
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//*  2026/12/09  玄人 幸道         IdP を、構成の SpRp:Authority で差し替えられるようにした（Keycloak。#762）
//**********************************************************************************

// **Open棟梁 の部品（SpRp_Blazor の Touryo）を使わず、Blazor WebAssembly 標準の認証
//   （Microsoft.AspNetCore.Components.WebAssembly.Authentication。MIT）で、MPAS にサインインする。**
// MPAS も Open棟梁 の部品を使っているので、同じ部品どうしでは仕様の読み違いを共有しうる。別の実装を相手にして、相互運用を確かめる。
// **ライブラリの既定のまま通すことを先に確かめる。** 既定から変えたものは、ここに理由を書く（Samples4SpRp/README.md 4.5 節にも）。
//   - 認可コード ＋ PKCE（S256）は既定（ResponseType = code）。id_token の検証・UserInfo は、ライブラリ（同梱の oidc-client-js）が行う
//   - 戻り先（authentication/login-callback）・ログアウトの戻り先（authentication/logout-callback）は既定のまま。
//     **IdP の登録と 1 文字も違ってはならないので、明示して書く**（既定は、アプリの基底の URL から作られる）
//   - 変えたもの：DefaultScopes に email を足す（既定は openid・profile。UserInfo の email を得るため）

using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SpRp_Blazor2;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

builder.Services.AddOidcAuthentication(options =>
{
    // IdP（既定は MPAS のスタブ）。**client_id は Samples4SpRp/container/Stub/Samples4SpRp.stub.json の SpRp_Blazor2 と同じ**
    //   **構成の SpRp:Authority があれば、それを使う**（wwwroot/appsettings.{環境名}.json。E2E の Spa2E2E.ps1 -Idp KCK）。
    //   **環境名はビルドで決まる**（.NET 10。dotnet build -p:WasmApplicationEnvironmentName=KCK で Keycloak。既定は Development）
    options.ProviderOptions.Authority = builder.Configuration["SpRp:Authority"] ?? Settings.Authority;
    options.ProviderOptions.ClientId = "6c0db9723553420c983f1785a6439a4e";
    options.ProviderOptions.ResponseType = "code";
    options.ProviderOptions.RedirectUri = Settings.AppRootUrl + "/authentication/login-callback";
    options.ProviderOptions.PostLogoutRedirectUri = Settings.AppRootUrl + "/authentication/logout-callback";
    options.ProviderOptions.DefaultScopes.Add("email");
});

await builder.Build().RunAsync();
