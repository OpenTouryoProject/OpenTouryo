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
//* クラス名        ：DtoApi
//* クラス日本語名  ：汎用 DTO を受け渡すリソース サーバの呼び出し
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

using System.Net.Http.Json;
using System.Text.Json;

using Touryo.Infrastructure.Public.Dto;

namespace App_Blazor.Services;

/// <summary>汎用 DTO を受け渡すリソース サーバの呼び出し</summary>
/// <remarks>
/// リソース サーバ（ASPNETWebService の BatchUpdateController・ShippersController）の応答は、
///   正常 : { "〈表の名前〉": "&lt;DTTables の JSON&gt;" } や { "count": 件数 } など
///   業務エラー : { "errorMessageID", "errorMessage", "errorInfo" }
/// **HTTP は 200 のまま、本文で業務エラーを返す**ので、本文を見て分ける。
/// </remarks>
public class DtoApi
{
    private readonly HttpClient _http;

    /// <summary>コンストラクタ</summary>
    /// <param name="http">HttpClient</param>
    public DtoApi(HttpClient http)
    {
        _http = http;
    }

    /// <summary>POST して、応答の JSON を返す</summary>
    /// <param name="url">URL</param>
    /// <param name="body">本文（null なら空）</param>
    /// <returns>応答の JSON（業務エラーなら DtoApiException）</returns>
    public async Task<JsonElement> PostAsync(string url, object? body)
    {
        using HttpResponseMessage response = body == null
            ? await _http.PostAsync(url, null)
            : await _http.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();

        using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement root = json.RootElement.Clone(); // JsonDocument を閉じても使えるように

        if (root.TryGetProperty("errorMessageID", out JsonElement id))
        {
            throw new DtoApiException(id.GetString() + " : " + root.GetProperty("errorMessage").GetString()
                + Environment.NewLine + root.GetProperty("errorInfo").GetString());
        }

        if (root.TryGetProperty("errorMSG", out JsonElement msg))
        {
            throw new DtoApiException(msg.ToString());
        }

        return root;
    }

    /// <summary>POST して、応答の表（DTTables の JSON）を返す</summary>
    /// <param name="url">URL</param>
    /// <param name="body">本文（null なら空）</param>
    /// <param name="property">表の JSON を持つプロパティの名前（camelCase）</param>
    /// <returns>表の集まり</returns>
    /// <remarks>**値は「DTTables の JSON」という文字列。** JSON の中の文字列なので、もう一度読む。</remarks>
    public async Task<DTTables> PostForTablesAsync(string url, object? body, string property)
    {
        JsonElement root = await this.PostAsync(url, body);
        return DTTables.JsonToDTTables(root.GetProperty(property).GetString()!);
    }

    /// <summary>表を、送る形（DTTables の JSON）にする</summary>
    /// <param name="table">表</param>
    /// <returns>DTTables の JSON</returns>
    public static string ToJson(DTTable table)
    {
        DTTables dtts = new DTTables();
        dtts.Add(table);
        return DTTables.DTTablesToJson(dtts);
    }
}

/// <summary>リソース サーバの業務エラー</summary>
public class DtoApiException : Exception
{
    /// <summary>コンストラクタ</summary>
    /// <param name="message">メッセージ</param>
    public DtoApiException(string message) : base(message) { }
}
