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
//* クラス日本語名  ：SpRp サンプル（Blazor2）の接続先
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

namespace SpRp_Blazor2
{
    /// <summary>SpRp_Blazor2 の接続先（#762）</summary>
    public static class Settings
    {
        /// <summary>IdP（MPAS のスタブ）</summary>
        public const string Authority = "https://localhost:44310";

        /// <summary>このアプリの URL（IdP に登録した戻り先の頭と同じ。StartUp.bat の --urls）</summary>
        public const string AppRootUrl = "http://localhost:5178";

        /// <summary>リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）の、Bearer を見る口</summary>
        public const string ClaimsUrl = "https://localhost:44335/api/json/claims";
    }
}
