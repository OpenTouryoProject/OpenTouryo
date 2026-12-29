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
//* クラス名        ：TrustedIssuer
//* クラス日本語名  ：資源サーバが信頼する認可サーバ（iss・jwks_uri・aud の組）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/29  玄人 幸道         新規作成（複数の認可サーバのアクセス トークンを、iss と aud を組で確かめる。#855）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>資源サーバが信頼する認可サーバ（iss・jwks_uri・aud の組）</summary>
    /// <remarks>
    /// 自由に利用できる。AccessToken.Verify の、組の一覧を受ける版（4 引数）に渡す（#855）。
    ///
    /// **aud は、iss ごとに書く。** aud の値は、それを出した認可サーバの名前空間の中の値である（RFC 7519 4.1.3 は、照合の約束を受ける側に任せる）。
    /// 認可サーバ A のクライアントの値を、認可サーバ B のトークンが名乗っても通らないよう、
    /// トークンの iss で選んだ組の aud だけで照合する。
    ///
    /// 作った後は値を変えられない（並行して使ってよい）。
    /// </remarks>
    public sealed class TrustedIssuer
    {
        /// <summary>コンストラクタ</summary>
        /// <param name="issuer">期待する iss（認可サーバの Issuer）。完全に一致させる</param>
        /// <param name="jwkSetUri">
        /// 認可サーバの JWK Set の URL（jwks_uri）。ヘッダの kid で鍵を引く（RemoteJwkSetStore）。
        /// https か、ループバックの http でなければ鍵を引かない（RemoteJwkSetStore.IsUsableKeySource）
        /// </param>
        /// <param name="audiences">期待する aud の集合（トークンの aud が、このいずれかを含めば通す）</param>
        /// <param name="requireAtJwt">
        /// true なら、ヘッダの typ が at+jwt（application/at+jwt）でなければ断る（RFC 9068 4）。
        /// at+jwt を付けない認可サーバ（Keycloak の既定など）だけ false にする
        /// </param>
        /// <exception cref="ArgumentNullException">issuer・jwkSetUri が空、audiences が null・空</exception>
        /// <exception cref="ArgumentException">audiences に空の値がある</exception>
        public TrustedIssuer(string issuer, string jwkSetUri, IEnumerable<string> audiences, bool requireAtJwt)
        {
            if (string.IsNullOrEmpty(issuer))
            {
                throw new ArgumentNullException(nameof(issuer));
            }

            if (string.IsNullOrEmpty(jwkSetUri))
            {
                throw new ArgumentNullException(nameof(jwkSetUri));
            }

            if (audiences == null)
            {
                throw new ArgumentNullException(nameof(audiences));
            }

            string[] auds = audiences.ToArray();
            if (auds.Length == 0)
            {
                throw new ArgumentNullException(nameof(audiences));
            }

            if (auds.Any(string.IsNullOrEmpty))
            {
                throw new ArgumentException("audiences must not contain an empty value.", nameof(audiences));
            }

            this.Issuer = issuer;
            this.JwkSetUri = jwkSetUri;
            this._audiences = auds;
            this.RequireAtJwt = requireAtJwt;
        }

        /// <summary>期待する iss</summary>
        public string Issuer { get; }

        /// <summary>JWK Set の URL（jwks_uri）</summary>
        public string JwkSetUri { get; }

        /// <summary>期待する aud の集合</summary>
        private readonly string[] _audiences;

        /// <summary>期待する aud の集合（写しを返す）</summary>
        public string[] Audiences
        {
            get
            {
                return (string[])this._audiences.Clone();
            }
        }

        /// <summary>typ が at+jwt であることを求めるか</summary>
        public bool RequireAtJwt { get; }

        /// <summary>期待する aud の集合（写さずに読む）</summary>
        internal IEnumerable<string> AudiencesInternal
        {
            get
            {
                return this._audiences;
            }
        }
    }
}
