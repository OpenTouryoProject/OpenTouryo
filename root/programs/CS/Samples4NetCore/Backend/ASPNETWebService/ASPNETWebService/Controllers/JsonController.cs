//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//**********************************************************************************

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
//* クラス名        ：JsonController
//* クラス日本語名  ：ASP.NET WebAPI JSON-RPCの個別Webメソッドを公開するサービス インターフェイス基盤。
//*
//* 作成日時        ：－
//* 作成者          ：生技
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/08/18  西野 大介         新規作成
//*  2026/08/21  玄人 幸道         CSRFが成立しない前提をコメントに明記（CodeQL誤検知）
//*  2026/10/15  玄人 幸道         コメント中のテストのパスを追随（#610）
//*  2026/11/05  玄人 幸道         Bearer の検証の結果を返す claims を追加（SPA のサンプルが使う。#649）
//*  2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
//*  2026/12/07  玄人 幸道         SPA のサンプルを JS/Samples4SpRp へ移したのに合わせた（#751）
//**********************************************************************************

using System;
using System.Data;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.ExceptionServices;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Cors;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

using Touryo.Infrastructure.Business.Presentation;
using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Framework.Common;
using Touryo.Infrastructure.Framework.Transmission;
using Touryo.Infrastructure.Framework.Exceptions;
using Touryo.Infrastructure.Framework.Util;
using Touryo.Infrastructure.Public.Db;
using Touryo.Infrastructure.Public.Dto;
using Touryo.Infrastructure.Public.Log;
using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Reflection;
using Touryo.Infrastructure.Public.Diagnostics;

using WSIFType_sample;
using WSServer_sample.Common;

namespace ASPNETWebService.Controllers
{
    /// <summary>
    /// ASP.NET WebAPI JSON-RPCの個別Webメソッドを公開するサービス インターフェイス基盤。
    /// </summary>
    /// <remarks>
    /// **OAuth2 の Resource Server であり、CSRF は成立しない。**
    ///   Cookie 認証を使わず（Startup.cs で UseAuthentication を無効化）、
    ///   認証は Authorization: Bearer ヘッダ。**ブラウザは自動付与しない。**
    ///   CORS も AllowCredentials を外してあり、資格情報を送らない構成。
    ///
    /// **ValidateAntiForgeryToken は付けないこと。**
    ///   非ブラウザのクライアント（Frameworks/Tests/Else/TestWebAPIClient）は
    ///   トークンを持たないため、付けると疎通が壊れる。
    ///   CodeQL の cs/web/missing-token-validation は false positive として dismiss 済み。
    /// </remarks>
    [EnableCors]
    [ApiController]
    [MyBaseAsyncApiController(httpAuthHeader:
        EnumHttpAuthHeader.None // 認証無くても通すので、
        | EnumHttpAuthHeader.Bearer)] // Bearer認証の結果をGetClaimsで検証。
    [Route("api/[controller]/[action]")]
    public class JsonController : ControllerBase
    {
        /// <summary>JsonSerializerSettings</summary>
        JsonSerializerSettings JSS = new JsonSerializerSettings {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        #region 疎通テスト用

        /// <summary>
        /// 疎通テスト用
        /// http(s)://hostName:portNum/api/json/testで疎通テスト可能。
        /// </summary>
        /// <returns>string</returns>
        [HttpGet]
        public string test()
        {
            return "test";
        }

        /// <summary>
        /// Bearer の検証の結果（Claims）を返す。
        /// GET http(s)://hostName:portNum/api/json/claims
        /// </summary>
        /// <returns>{ userName, roles, scopes }（JSON）</returns>
        /// <remarks>
        /// **SPA のサンプル（JS/Samples4SpRp）が、アクセス トークンが受け付けられたかを見るのに使う**（#649）。
        /// 認証はクラスの属性（None | Bearer）。**トークンが無い・検証に失敗したときも通し、userName は「未認証」になる。**
        /// 検証に通れば userName は access_token の sub。**トークンそのものは返さない。**
        /// </remarks>
        [HttpGet]
        public ContentResult claims()
        {
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            return this.Content(JsonConvert.SerializeObject(
                new { UserName = userName, Roles = roles, Scopes = scopes }, JSS), "application/json");
        }

        #endregion

        #region グローバル変数

        /// <summary>インプロセス呼び出しの名前解決シングルトン クラス</summary>
        /// <remarks>
        /// 初期化は起動時の１回のみであり、
        /// 読み取り専用のデータを保持する場合
        /// のみに適用するデザインパターンとする。
        /// </remarks>
        private static InProcessNameService IPR_NS = new InProcessNameService();

        #endregion

        /// <summary>非同期化のため</summary>
        public class AsyncRetVal
        {
            /// <summary>返すべきエラーの情報</summary>
            public Dictionary<string, string> WsErrorInfo = null;
            /// <summary>戻り値</summary>
            public BaseReturnValue ReturnValue = null;
        }

        #region ASP.NET WebAPI JSON-RPCのWebメソッド

        #region 個別部

        /// <summary>
        /// POST JsonController/SelectCount
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> SelectCount([FromForm] WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "SelectCount", "SelectCount",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    string message = testReturnValue.Obj.ToString() + "件のデータがあります";
                    ret = new { Message = message };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/SelectAll_DT
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll_DT([FromForm] WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "SelectAll_DT", "SelectAll_DT",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    DataTable dt = (DataTable)testReturnValue.Obj;

                    // 一部、DataToDictionaryのテストコード
                    DataToDictionary d2d = null;
                    List<Dictionary<string, string>> list = null;

                    d2d = new DataToDictionary(
                        new Dictionary<string, string>()
                        {
                            { "ShipperID", "_ShipperID"},
                            { "CompanyName", "_CompanyName"},
                            { "Phone", "_Phone"}
                        },
                        null, null);
                    list = d2d.DataTableToDictionaryList(dt);
                    Debug.WriteLine(ObjectInspector.Inspect(list));

                    d2d = new DataToDictionary(null, null, null);
                    list = d2d.DataTableToDictionaryList(dt);
                    Debug.WriteLine(ObjectInspector.Inspect(list));

                    ret = new { Message = "", Result = list };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/SelectAll_DS
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll_DS([FromForm] WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "SelectAll_DS", "SelectAll_DS",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    DataTable dt = ((DataSet)testReturnValue.Obj).Tables[0]; 
                    DataToDictionary d2d = new DataToDictionary(null, null, null);
                    ret = new { Message = "", Result = d2d.DataTableToDictionaryList(dt) };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/SelectAll_DR
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll_DR([FromForm] WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "SelectAll_DR", "SelectAll_DR",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    DataTable dt = (DataTable)testReturnValue.Obj;
                    DataToDictionary d2d = new DataToDictionary(
                        new Dictionary<string, string>
                        {
                            { "c1", "ShipperID" },
                            { "c2", "CompanyName" },
                            { "c3", "Phone" }
                        }, "", "");
                    ret = new { Message = "", Result = d2d.DataTableToDictionaryList(dt) };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/SelectAll_DSQL
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> SelectAll_DSQL([FromForm] WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "SelectAll_DSQL", "SelectAll_DSQL",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            testParameterValue.OrderColumn = param.OrderColumn;
            testParameterValue.OrderSequence = param.OrderSequence;

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    DataTable dt = (DataTable)testReturnValue.Obj;
                    DataToDictionary d2d = new DataToDictionary(null, null, null);
                    ret = new { Message = "", Result = d2d.DataTableToDictionaryList(dt) };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/Select
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> Select(WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "Select", "Select",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            testParameterValue.ShipperID = param.Shipper.ShipperID;

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    Dictionary<string, string> dic = new Dictionary<string, string>()
                    {
                        { "ShipperID", testReturnValue.ShipperID.ToString()},
                        { "CompanyName", testReturnValue.CompanyName},
                        { "Phone", testReturnValue.Phone}
                    };
                    ret = new { Message = "", Result = dic };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/Insert
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> Insert(WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "Insert", "Insert",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            testParameterValue.CompanyName = param.Shipper.CompanyName;
            testParameterValue.Phone = param.Shipper.Phone;

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    string message = testReturnValue.Obj.ToString() + "件追加";
                    
                    ret = new { Message = message };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/Update
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> Update(WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "Update", "Update",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            testParameterValue.ShipperID = param.Shipper.ShipperID;
            testParameterValue.CompanyName = param.Shipper.CompanyName;
            testParameterValue.Phone = param.Shipper.Phone;

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;

                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    string message = testReturnValue.Obj.ToString() + "件更新";
                    
                    ret = new { Message = message };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        /// <summary>
        /// POST JsonController/Delete
        /// </summary>
        /// <param name="param">引数</param>
        /// <returns>戻り値</returns>
        [HttpPost]
        public async Task<ContentResult> Delete(WebApiParams param)
        {
            // Claimを取得する。
            string userName, roles, scopes, ipAddress;
            MyBaseAsyncApiController.GetClaims(out userName, out roles, out scopes, out ipAddress);

            // 引数クラスを生成
            // 下位（Ｂ・Ｄ層）は、テスト クラスを流用する
            TestParameterValue testParameterValue
                = new TestParameterValue(
                    "JsonController", "Delete", "Delete",
                    param.ddlDap + "%" + param.ddlMode1 + "%" + param.ddlMode2 + "%" + param.ddlExRollback,
                    new MyUserInfo(userName, ipAddress));

            testParameterValue.ShipperID = param.Shipper.ShipperID;

            // 非同期呼び出し
            AsyncRetVal asyncRetVal = await this.Call("testInProcess", testParameterValue);            

            object ret = null;

            if (asyncRetVal.WsErrorInfo != null)
            {
                // ランタイムエラー
                ret = new { ExceptionMSG = asyncRetVal.WsErrorInfo };
            }
            else
            {
                TestReturnValue testReturnValue = (TestReturnValue)asyncRetVal.ReturnValue;

                if (testReturnValue.ErrorFlag == true)
                {
                    // 結果（業務続行可能なエラー）
                    asyncRetVal.WsErrorInfo = new Dictionary<string, string>();
                    asyncRetVal.WsErrorInfo["ErrorMessageID"] = testReturnValue.ErrorMessageID;
                    asyncRetVal.WsErrorInfo["ErrorMessage"] = testReturnValue.ErrorMessage;
                    asyncRetVal.WsErrorInfo["ErrorInfo"] = testReturnValue.ErrorInfo;
                    
                    ret = new { ErrorMSG = asyncRetVal.WsErrorInfo };
                }
                else
                {
                    // 結果（正常系）
                    string message = testReturnValue.Obj.ToString() + "件削除";
                    
                    ret = new { Message = message };
                }
            }

            return this.Content(JsonConvert.SerializeObject(ret, JSS));
        }

        #endregion

        #region 共通部

        /// <summary>ASP.NET WebAPI JSON-RPCの個別Webメソッドの共通部</summary>
        /// <param name="serviceName">サービス名</param>
        /// <param name="parameterValue">引数</param>
        /// <returns>
        /// AsyncRetVal（非同期化のため）
        /// ・WsErrorInfo：返すべきエラーの情報
        /// ・ReturnValue：戻り値
        /// </returns>
        private async Task<AsyncRetVal> Call(
            string serviceName, 
            BaseParameterValue parameterValue)
        {
            // ステータス
            string status = "－";
            
            #region 呼出し制御関係の変数

            // アセンブリ名
            string assemblyName = "";

            // クラス名
            string className = "";

            #endregion

            #region 引数・戻り値関係の変数

            BaseReturnValue returnValue = null;

            // エラー情報（XMLフォーマット）
            Dictionary<string, string> wsErrorInfo = new Dictionary<string, string>();

            // エラー情報（ログ出力用）
            string errorType = ""; // 2009/09/15-この行
            string errorMessageID = "";
            string errorMessage = "";
            string errorToString = "";

            #endregion

            try
            {
                // 開始ログの出力
                LogIF.InfoLog("SERVICE-IF", FxLiteral.SIF_STATUS_START);

                #region 名前解決

                // ★
                status = FxLiteral.SIF_STATUS_NAME_SERVICE;

                // 名前解決（インプロセス）
                JsonController.IPR_NS.NameResolution(serviceName, out assemblyName, out className);

                #endregion

                #region 引数の.NETオブジェクト化（ＵＯＣ）

                // ★
                status = FxLiteral.SIF_STATUS_DESERIALIZE;
                                
                // 引数クラスをパラメタ セットに格納
                object[] paramSet = new object[] { parameterValue, DbEnum.IsolationLevelEnum.User };

                #endregion

                #region 認証処理（ＵＯＣ）

                // MyBaseApiControllerに実装する。

                #endregion

                #region Ｂ層・Ｄ層呼出し

                // ★
                status = FxLiteral.SIF_STATUS_INVOKE;

                try
                {
                    // Ｂ層・Ｄ層呼出し

                    try
                    {
                        // Ｂ層・Ｄ層呼出し
                        Task<BaseReturnValue> result = (Task<BaseReturnValue>)Latebind.InvokeMethod(
                            assemblyName, className,
                            FxLiteral.TRANSMISSION_INPROCESS_ASYNC_METHOD_NAME, paramSet);
                        returnValue = await result;
                    }
                    catch (System.Reflection.TargetInvocationException rtEx)
                    {
                        //// InnerExceptionを投げなおす。
                        //throw rtEx.InnerException;

                        // スタックトレースを保って InnerException を throw
                        ExceptionDispatchInfo.Capture(rtEx.InnerException).Throw();
                    }
                }
                catch (System.Reflection.TargetInvocationException rtEx)
                {
                    // InnerExceptionを投げなおす。
                    throw rtEx.InnerException;
                }

                #endregion

                // ★
                status = "";

                // 戻り値を返す。
                return new AsyncRetVal
                {
                    WsErrorInfo = null,
                    ReturnValue = returnValue
                };
            }
            //catch (BusinessApplicationException baEx)
            //{
            // ここには来ない↑
            //}
            catch (BusinessSystemException bsEx)
            {
                // エラー情報を設定する。
                // システム例外
                wsErrorInfo["ErrorType"] = FxEnum.ErrorType.BusinessSystemException.ToString();
                wsErrorInfo["MessageID"] = bsEx.messageID;
                wsErrorInfo["Message"] = bsEx.Message;

                // ログ出力用の情報を保存
                errorType = FxEnum.ErrorType.BusinessSystemException.ToString(); // 2009/09/15-この行
                errorMessageID = bsEx.messageID;
                errorMessage = bsEx.Message;

                errorToString = bsEx.ToString();

                // エラー情報を戻す。
                return new AsyncRetVal
                {
                    WsErrorInfo = wsErrorInfo,
                    ReturnValue = returnValue
                };
            }
            catch (FrameworkException fxEx)
            {
                // エラー情報を設定する。
                // フレームワーク例外
                // ★ インナーエクセプション情報は消失
                wsErrorInfo["ErrorType"] = FxEnum.ErrorType.FrameworkException.ToString();
                wsErrorInfo["MessageID"] = fxEx.messageID;
                wsErrorInfo["Message"] = fxEx.Message;
                
                // ログ出力用の情報を保存
                errorType = FxEnum.ErrorType.FrameworkException.ToString(); // 2009/09/15-この行
                errorMessageID = fxEx.messageID;
                errorMessage = fxEx.Message;

                errorToString = fxEx.ToString();

                // エラー情報を戻す。
                return new AsyncRetVal
                {
                    WsErrorInfo = wsErrorInfo,
                    ReturnValue = returnValue
                };
            }
            catch (Exception ex)
            {
                // エラー情報を設定する。
                // フレームワーク例外
                // ★ インナーエクセプション情報は消失
                wsErrorInfo["ErrorType"] = FxEnum.ErrorType.ElseException.ToString();
                wsErrorInfo["MessageID"] = "-";
                wsErrorInfo["Message"] = ex.ToString();
                
                // ログ出力用の情報を保存
                errorType = FxEnum.ErrorType.ElseException.ToString(); // 2009/09/15-この行
                errorMessageID = "-";
                errorMessage = ex.Message;

                // どちらを戻すべきか？
                // Muの場合は、Messageがデフォ
                errorToString = ex.Message;
                //errorToString = ex.ToString();

                // エラー情報を戻す。
                return new AsyncRetVal
                {
                    WsErrorInfo = wsErrorInfo,
                    ReturnValue = returnValue
                };
            }
            finally
            {
                // 用途によってSessionを解放するかどうかを検討。

                //// Sessionステートレス
                //Session.Clear();
                //Session.Abandon();

                // 終了ログの出力
                if (status == "")
                {
                    // 終了ログ出力
                    LogIF.InfoLog("SERVICE-IF", "正常終了");
                }
                else
                {
                    // 終了ログ出力
                    LogIF.ErrorLog("SERVICE-IF",
                        "異常終了"
                        + "：" + status + "\r\n"
                        + "エラー タイプ：" + errorType + "\r\n" // 2009/09/15-この行
                        + "エラー メッセージID：" + errorMessageID + "\r\n"
                        + "エラー メッセージ：" + errorMessage + "\r\n"
                        + errorToString + "\r\n");
                }
            }
        }

        #endregion

        #endregion
    }
}
