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
//* クラス名        ：ShippersController
//* クラス日本語名  ：汎用 DTO を使用した、Shippers の CRUD の WebAPI
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

using System.Data;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

using ASPNETWebService.Logic.Business;
using ASPNETWebService.Logic.Common;

using Touryo.Infrastructure.Business.Presentation;
using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Public.Db;
using Touryo.Infrastructure.Public.Dto;
using Touryo.Infrastructure.Public.Security;

namespace ASPNETWebService.Controllers
{
    /// <summary>汎用 DTO を使用した、Shippers の CRUD の WebAPI</summary>
    /// <remarks>
    /// **受け渡しは、すべて汎用 DTO（DTTables）の JSON。**（#573）
    ///   取得 : DataTable → DTTable.FromDataTable(dt, keepOriginal: true) → DTTables → JSON
    ///   追加・更新・削除 : JSON（1 行の表）→ DTTables → ToDataTable() → RowState と Original が戻った DataTable
    ///   フロントエンド（JS/Samples/App_Blazor）は、受けた表の 1 行を画面にバインドし、
    ///   行の状態（Added・Modified・Deleted）を付けて送り返す。
    ///
    /// JsonController にも Shippers の CRUD があるが、Dictionary の JSON で返す（テスト クライアント・Golden が使う）。
    /// そちらは変えず、汎用 DTO の版をここに分けた。
    ///
    /// **OAuth2 の Resource Server であり、CSRF は成立しない。**（BatchUpdateController と同じ）
    ///   認証は Authorization: Bearer ヘッダで、ブラウザは自動付与しない。ValidateAntiForgeryToken は付けない。
    /// </remarks>
    [EnableCors]
    [ApiController]
    [MyBaseAsyncApiController(httpAuthHeader:
        EnumHttpAuthHeader.None      // 認証無くても通すので、
        | EnumHttpAuthHeader.Bearer)] // Bearer認証の結果をGetClaimsで検証。
    [Route("api/[controller]/[action]")]
    public class ShippersController : ControllerBase
    {
        /// <summary>シリアライズの設定</summary>
        /// <remarks>BatchUpdateController と同じく camelCase で返す。</remarks>
        private readonly JsonSerializerSettings JSS = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        #region 疎通

        /// <summary>疎通確認</summary>
        /// <returns>string</returns>
        /// <remarks>http(s)://hostName:portNum/api/shippers/test で疎通テスト可能。</remarks>
        [HttpGet]
        public string test()
        {
            return "test";
        }

        #endregion

        #region 取得

        /// <summary>一覧を DTTables の JSON で返す</summary>
        /// <returns>ContentResult（{ "shippers": "&lt;DTTables の JSON&gt;" }）</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll()
        {
            ShippersReturnValue returnValue = await this.CallLayerB("SelectAll", null, null);
            return this.CreateTableResponse(returnValue);
        }

        /// <summary>1 件を DTTables の JSON で返す</summary>
        /// <param name="param">引数（shipperID。省けば行の無い表）</param>
        /// <returns>ContentResult（{ "shippers": "&lt;DTTables の JSON&gt;" }）</returns>
        /// <remarks>**keepOriginal: true で作る。** 編集後に更新・削除へ戻ってくるため。</remarks>
        [HttpPost]
        public async Task<ContentResult> Select(ShippersParams param)
        {
            ShippersReturnValue returnValue = await this.CallLayerB("Select", param?.ShipperID, null);
            return this.CreateTableResponse(returnValue);
        }

        #endregion

        #region 追加・更新・削除

        /// <summary>追加する（Added の 1 行）</summary>
        /// <param name="param">引数（shippers）</param>
        /// <returns>ContentResult（{ "count": 件数 }）</returns>
        [HttpPost]
        public async Task<ContentResult> Insert(ShippersParams param)
        {
            return await this.Save("Insert", param);
        }

        /// <summary>更新する（Modified の 1 行。変更前の値で楽観排他）</summary>
        /// <param name="param">引数（shippers）</param>
        /// <returns>ContentResult（{ "count": 件数 }）</returns>
        [HttpPost]
        public async Task<ContentResult> Update(ShippersParams param)
        {
            return await this.Save("Update", param);
        }

        /// <summary>削除する（Deleted の 1 行。取得時の値で楽観排他）</summary>
        /// <param name="param">引数（shippers）</param>
        /// <returns>ContentResult（{ "count": 件数 }）</returns>
        [HttpPost]
        public async Task<ContentResult> Delete(ShippersParams param)
        {
            return await this.Save("Delete", param);
        }

        #endregion

        #region ユーティリティ

        /// <summary>追加・更新・削除の共通部分</summary>
        /// <param name="methodName">メソッド名（UOC_〈methodName〉 が呼ばれる）</param>
        /// <param name="param">引数</param>
        /// <returns>ContentResult</returns>
        private async Task<ContentResult> Save(string methodName, ShippersParams param)
        {
            DataTable dt = null;

            if (param != null && !string.IsNullOrEmpty(param.Shippers))
            {
                DTTables dtts = DTTables.JsonToDTTables(param.Shippers);
                if (dtts.Count != 0)
                {
                    dt = dtts[0].ToDataTable();
                }
            }

            // 表が無い・行の状態が合わないときは、Ｂ層が業務例外（W0001）にする。
            ShippersReturnValue returnValue = await this.CallLayerB(methodName, null, dt);

            if (returnValue.ErrorFlag)
            {
                return this.CreateErrorResponse(returnValue);
            }

            return this.Content(JsonConvert.SerializeObject(
                new { Count = returnValue.Count }, this.JSS));
        }

        /// <summary>Ｂ層を呼ぶ</summary>
        /// <param name="methodName">メソッド名（UOC_〈methodName〉 が呼ばれる）</param>
        /// <param name="shipperID">主キー（1 件の取得）</param>
        /// <param name="dt">追加・更新・削除の対象（不要なら null）</param>
        /// <returns>戻り値クラス</returns>
        private async Task<ShippersReturnValue> CallLayerB(string methodName, int? shipperID, DataTable dt)
        {
            // Claim を取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            ShippersParameterValue parameterValue = new ShippersParameterValue(
                "ShippersController", "-", methodName, methodName,
                new MyUserInfo(userName, ipAddress));

            parameterValue.ShipperID = shipperID;
            parameterValue.Shippers = dt;

            ShippersLayerB layerB = new ShippersLayerB();

            // Ｂ層呼出し＋都度コミット
            return (ShippersReturnValue)await layerB.DoBusinessLogicAsync(
                parameterValue, DbEnum.IsolationLevelEnum.DefaultTransaction);
        }

        /// <summary>表を DTTables の JSON で返す</summary>
        /// <param name="returnValue">戻り値クラス</param>
        /// <returns>ContentResult</returns>
        private ContentResult CreateTableResponse(ShippersReturnValue returnValue)
        {
            if (returnValue.ErrorFlag)
            {
                return this.CreateErrorResponse(returnValue);
            }

            DTTables dtts = new DTTables();
            dtts.Add(DTTable.FromDataTable(returnValue.Shippers, true));

            return this.Content(JsonConvert.SerializeObject(
                new { Shippers = DTTables.DTTablesToJson(dtts) }, this.JSS));
        }

        /// <summary>業務エラーの応答を作る</summary>
        /// <param name="returnValue">戻り値クラス</param>
        /// <returns>ContentResult</returns>
        private ContentResult CreateErrorResponse(ShippersReturnValue returnValue)
        {
            return this.Content(JsonConvert.SerializeObject(new
            {
                ErrorMessageID = returnValue.ErrorMessageID,
                ErrorMessage = returnValue.ErrorMessage,
                ErrorInfo = returnValue.ErrorInfo
            }, this.JSS));
        }

        #endregion
    }

    /// <summary>Shippers の CRUD の引数</summary>
    public class ShippersParams
    {
        /// <summary>主キー（1 件の取得）</summary>
        public int? ShipperID { get; set; }

        /// <summary>DTTables の JSON（追加・更新・削除の 1 行）</summary>
        public string Shippers { get; set; }
    }
}
