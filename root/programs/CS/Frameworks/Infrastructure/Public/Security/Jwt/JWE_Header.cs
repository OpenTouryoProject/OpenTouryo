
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
//* クラス名        ：JWE_Header
//* クラス日本語名  ：JWE Header
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/01/29  西野 大介         新規作成
//*  2026/10/15  玄人 幸道         typ を設定できるようにした（readonly を外した。#615）
//*  2026/12/19  玄人 幸道         cty（中身の種類。RFC 7516 4.1.12）を足した（既定は出さない。#826）
//*  2026/12/19  玄人 幸道         Create(payload, typ, cty) のための浅い複製 ShallowCopy を足した（internal。#836）
//**********************************************************************************

using Newtonsoft.Json.Linq;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JWE Header</summary>
    public class JWE_Header
    {
        /// <summary>
        /// alg=RSA-OAEP
        /// JWEの鍵交換アルゴリズムを指定する。
        /// A256GCMの鍵交換アルゴリズムのみサポート。
        /// </summary>
        public string alg = "";

        /// <summary>
        /// alg=A256GCM
        /// JWEの暗号化アルゴリズムを指定する。
        /// A256GCMの暗号化アルゴリズムのみサポート。
        /// </summary>
        public string enc = "";

        /// <summary>
        /// typ=JWT(JWSもJWTらしい)
        /// アサーションのタイプを指定。既定は JWT。
        /// </summary>
        /// <remarks>
        /// 暗号化の前に JWE.JWEHeader から設定できる。（#615）
        /// null にすると、ヘッダに typ を出さない。
        /// 以前は readonly で、設定できず、復号時にもヘッダの値が読み込まれなかった。
        /// </remarks>
        public string typ = JwtConst.JWT;

        /// <summary>
        /// cty=中身（平文）の種類（RFC 7516 4.1.12）
        /// </summary>
        /// <remarks>
        /// 暗号化の前に設定できる（#826）。既定は null で、ヘッダに出さない（既存の JWE の形は変わらない）。
        /// JWT でない平文を Create(byte[]) で暗号化するときなどに、用途の値を入れる（"application/" は省いてよい）。
        /// Nested JWT（中が JWS）なら "JWT"（RFC 7519 5.2）。復号の口は cty を見ない。
        /// 型を JToken にしているのは、復号時のヘッダの読み込みで、文字列でない値が来ても例外にしないため
        /// （JWS_Header.jwk と同じ。文字列はそのまま代入できる）。
        /// </remarks>
        public JToken cty = null;

        /// <summary>浅い複製を作る（Create(payload, typ, cty) が、インスタンスのヘッダを書き換えずに作るため。#836）</summary>
        /// <returns>同じ型の複製（jwk・cty などの JToken は同じものを指す）</returns>
        internal JWE_Header ShallowCopy()
        {
            return (JWE_Header)this.MemberwiseClone();
        }
    }
}
