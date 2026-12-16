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
//* クラス名        ：ShortRsaKeyJws
//* クラス日本語名  ：短い RSA の鍵で署名した JWS を作る（検証の口が、相手の短い鍵を断ることを確かめるため）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/15  玄人 幸道         新規作成（#816）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;

namespace TestFramework.Authentication
{
    /// <summary>短い RSA の鍵で署名した JWS を作る</summary>
    /// <remarks>
    /// JWS の署名器（JWS_RS*・JWS_PS*）は、2048 ビットより短い鍵を受け取ると例外にする（RFC 7518 3.3・3.5。#816）。
    /// 相手（DPoP の証明のクライアント・JWK Set の持ち主など）が短い鍵で署名した JWS を、検証の口が断ることを確かめるため、
    /// .NET の RSA で直に署名する。
    /// </remarks>
    internal static class ShortRsaKeyJws
    {
        /// <summary>JWS を、ヘッダを書き換えてから、渡した鍵で署名し直す</summary>
        /// <param name="jws">JWS（部品で作ったもの。ペイロードはそのまま使う）</param>
        /// <param name="rsa">署名に使う鍵（秘密鍵）</param>
        /// <param name="alg">alg（RS256・RS384・RS512・PS256・PS384・PS512）</param>
        /// <param name="editHeader">ヘッダの書き換え（null なら書き換えない）</param>
        /// <returns>署名し直した JWS</returns>
        internal static string ReSign(string jws, RSA rsa, string alg, Action<JObject> editHeader = null)
        {
            string[] parts = jws.Split('.');
            JObject header = JObject.Parse(Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(parts[0])));
            header["alg"] = alg;

            if (editHeader != null)
            {
                editHeader(header);
            }

            string signingInput = CustomEncode.ToBase64UrlString(
                Encoding.UTF8.GetBytes(header.ToString(Formatting.None))) + "." + parts[1];

            HashAlgorithmName hash =
                alg.EndsWith("256", StringComparison.Ordinal) ? HashAlgorithmName.SHA256 :
                alg.EndsWith("384", StringComparison.Ordinal) ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA512;
            RSASignaturePadding padding =
                alg.StartsWith("PS", StringComparison.Ordinal) ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;

            byte[] signature = rsa.SignData(Encoding.UTF8.GetBytes(signingInput), hash, padding);
            return signingInput + "." + CustomEncode.ToBase64UrlString(signature);
        }
    }
}
