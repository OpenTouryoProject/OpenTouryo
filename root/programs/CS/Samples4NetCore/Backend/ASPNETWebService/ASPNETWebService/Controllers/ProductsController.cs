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
//* クラス名        ：ProductsController
//* クラス日本語名  ：Products の表編集（選択肢付き）の WebAPI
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
    /// <summary>Products の表編集（選択肢付き）の WebAPI</summary>
    /// <remarks>
    /// BatchUpdateController（Suppliers。#570）と同じ形で、**一覧に選択肢の表を添える。**
    ///
    ///   一覧 : POST api/products/SelectAll
    ///          → { "products": "&lt;DTTables の JSON&gt;" }
    ///             DTTables は 3 つの表を持つ。
    ///               Products   … 編集の対象。keepOriginal: true（楽観排他のため。#567）
    ///               Suppliers  … SupplierID の選択肢（SupplierID・CompanyName）
    ///               Categories … CategoryID の選択肢（CategoryID・CategoryName）
    ///   更新 : POST api/products/BatchUpdate ← { "products": "&lt;DTTables の JSON&gt;" }
    ///          → { "insertCount", "updateCount", "deleteCount" }
    ///          **読むのは Products の表だけ。** 選択肢の表が入っていても無視する（マスタは更新しない）。
    ///   業務エラーは { "errorMessageID", "errorMessage", "errorInfo" }
    ///
    /// 認証・CSRF の扱いは BatchUpdateController の remarks と同じ（Bearer。Cookie を使わない）。
    /// </remarks>
    [EnableCors]
    [ApiController]
    [MyBaseAsyncApiController(httpAuthHeader:
        EnumHttpAuthHeader.None      // 認証無くても通すので、
        | EnumHttpAuthHeader.Bearer)] // Bearer認証の結果をGetClaimsで検証。
    [Route("api/[controller]/[action]")]
    public class ProductsController : ControllerBase
    {
        /// <summary>編集の対象の表の名前</summary>
        private const string TableName = "Products";

        /// <summary>シリアライズの設定（camelCase で返す）</summary>
        private readonly JsonSerializerSettings JSS = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        #region 疎通

        /// <summary>疎通確認</summary>
        /// <returns>string</returns>
        /// <remarks>http(s)://hostName:portNum/api/products/test で疎通テスト可能。</remarks>
        [HttpGet]
        public string test()
        {
            return "test";
        }

        #endregion

        #region 一覧取得

        /// <summary>Products の一覧と選択肢を、DTTables の JSON で返す</summary>
        /// <returns>ContentResult</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll()
        {
            ProductsReturnValue returnValue = await this.CallLayerB("SelectAll", null);

            if (returnValue.ErrorFlag)
            {
                return this.CreateErrorResponse(returnValue);
            }

            DTTables dtts = new DTTables();
            dtts.Add(DTTable.FromDataTable(returnValue.Products, true));
            // 選択肢は送り返されないので、変更前の値（Original）は要らない
            dtts.Add(DTTable.FromDataTable(returnValue.Suppliers));
            dtts.Add(DTTable.FromDataTable(returnValue.Categories));

            return this.Content(JsonConvert.SerializeObject(
                new { Products = DTTables.DTTablesToJson(dtts) }, this.JSS));
        }

        #endregion

        #region バッチ更新

        /// <summary>編集済みの DTTables を受け取り、バッチ更新する</summary>
        /// <param name="param">引数</param>
        /// <returns>ContentResult</returns>
        [HttpPost]
        public async Task<ContentResult> BatchUpdate(ProductsParams param)
        {
            if (param == null || string.IsNullOrEmpty(param.Products))
            {
                return this.Content(JsonConvert.SerializeObject(
                    new { ErrorMSG = "更新対象がありません。" }, this.JSS));
            }

            DTTables dtts = DTTables.JsonToDTTables(param.Products);

            DataTable dt = null;
            foreach (DTTable dtt in dtts)
            {
                if (dtt.TableName == ProductsController.TableName)
                {
                    dt = dtt.ToDataTable();
                    break;
                }
            }

            ProductsReturnValue returnValue = await this.CallLayerB("BatchUpdate", dt);

            if (returnValue.ErrorFlag)
            {
                return this.CreateErrorResponse(returnValue);
            }

            return this.Content(JsonConvert.SerializeObject(new
            {
                returnValue.InsertCount,
                returnValue.UpdateCount,
                returnValue.DeleteCount
            }, this.JSS));
        }

        #endregion

        #region ユーティリティ

        /// <summary>Ｂ層を呼ぶ</summary>
        /// <param name="methodName">メソッド名（UOC_〈methodName〉 が呼ばれる）</param>
        /// <param name="dt">バッチ更新の対象（不要なら null）</param>
        /// <returns>戻り値クラス</returns>
        private async Task<ProductsReturnValue> CallLayerB(string methodName, DataTable dt)
        {
            // Claim を取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            ProductsParameterValue parameterValue = new ProductsParameterValue(
                "ProductsController", "-", methodName, methodName,
                new MyUserInfo(userName, ipAddress));

            parameterValue.Products = dt;

            ProductsLayerB layerB = new ProductsLayerB();

            // Ｂ層呼出し＋都度コミット
            return (ProductsReturnValue)await layerB.DoBusinessLogicAsync(
                parameterValue, DbEnum.IsolationLevelEnum.DefaultTransaction);
        }

        /// <summary>業務エラーの応答を作る</summary>
        /// <param name="returnValue">戻り値クラス</param>
        /// <returns>ContentResult</returns>
        private ContentResult CreateErrorResponse(ProductsReturnValue returnValue)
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

    /// <summary>Products のバッチ更新の引数</summary>
    public class ProductsParams
    {
        /// <summary>DTTables の JSON（Products の表を含む）</summary>
        public string Products { get; set; }
    }
}
