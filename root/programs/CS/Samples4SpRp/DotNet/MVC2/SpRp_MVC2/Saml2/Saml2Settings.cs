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
//* クラス名        ：Saml2Settings
//* クラス日本語名  ：SpRp サンプル（MVC2）の SAML2 の構成（ITfoxtec.Identity.Saml2）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.ServiceModel.Security;
using System.Threading;
using System.Threading.Tasks;

using ITfoxtec.Identity.Saml2;
using ITfoxtec.Identity.Saml2.Schemas;
using ITfoxtec.Identity.Saml2.Schemas.Metadata;

using Microsoft.Extensions.Configuration;

namespace SpRp_MVC2.Saml2
{
    /// <summary>SAML2 の構成（ITfoxtec の Saml2Configuration）を作る</summary>
    /// <remarks>
    /// **IdP の値（entityID・SSO の口・署名の証明書）は、IdP のメタデータから引く**（初めて使うときに 1 回。スタブが後から起動しても読める）。
    ///
    /// ライブラリの既定から変えたもの（README の 4.3 節）
    ///   - **CertificateValidationMode = None・RevocationMode = NoCheck**：IdP の署名の証明書は、テスト用の自己署名の証明書で、
    ///     信頼の連鎖を検証できない。**信頼はメタデータに載った証明書そのもの**（SignatureValidationCertificates）で決める。
    ///     本番では、IdP の証明書の配り方に合わせて決めること
    ///
    /// **MPAS を相手にすると、いまは応答の検証で断る**（Open棟梁 の不適合。CreateAsync のコメントと README の 4.3 節）。
    /// </remarks>
    public class Saml2Settings
    {
        private readonly IConfiguration _config;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        private EntityDescriptor _idp;

        /// <summary>コンストラクタ</summary>
        /// <param name="config">構成</param>
        /// <param name="httpClientFactory">メタデータを読む HttpClient</param>
        public Saml2Settings(IConfiguration config, IHttpClientFactory httpClientFactory)
        {
            this._config = config;
            this._httpClientFactory = httpClientFactory;
        }

        /// <summary>SP の entityID（AuthnRequest の Issuer）</summary>
        /// <remarks>**MPAS は、Issuer の「http://」を除いた値を client_id として引く**（登録の redirect_uri_saml・jwk_rsa_publickey）。</remarks>
        public string Issuer => this._config["SpRp:Saml2:Issuer"];

        /// <summary>構成を作る</summary>
        /// <param name="signAuthnRequest">AuthnRequest に署名するか</param>
        /// <returns>Saml2Configuration</returns>
        public async Task<Saml2Configuration> CreateAsync(bool signAuthnRequest)
        {
            EntityDescriptor idp = await this.GetIdpAsync();

            Saml2Configuration c = new Saml2Configuration
            {
                Issuer = this.Issuer,
                SignatureAlgorithm = Saml2SecurityAlgorithms.RsaSha256Signature,
                CertificateValidationMode = X509CertificateValidationMode.None,
                RevocationMode = X509RevocationMode.NoCheck,
                AllowedIssuer = idp.EntityId,
                SingleSignOnDestination = idp.IdPSsoDescriptor.SingleSignOnServices.First().Location,
            };
            c.AllowedAudienceUris.Add(this.Issuer);

            // **署名の正規化は、ライブラリの既定（Exclusive C14N だけを受ける）のまま。**
            //   MPAS（Open棟梁 の SignedXml2）の応答の署名は、SignedInfo の正規化が Inclusive C14N なので、いまは検証で断る（#762 で見つけた。
            //   SAML 2.0 Core 5.4.3 は Exclusive C14N を SHOULD とする）。ITfoxtec は Inclusive を受ける設定を持たないので、ここでは回避できない
            c.SignatureValidationCertificates.AddRange(idp.IdPSsoDescriptor.SigningCertificates);

            if (signAuthnRequest)
            {
                // **署名鍵（テスト用の鍵）。IdP には、その公開鍵を登録してある**（jwk_rsa_publickey。OIDC の private_key_jwt と同じ鍵）
                c.SigningCertificate = X509CertificateLoader.LoadPkcs12FromFile(
                    this._config["SpRp:Saml2:SigningPfxFilePath"], this._config["SpRp:Saml2:SigningPfxPassword"],
                    X509KeyStorageFlags.EphemeralKeySet);
                // **鍵を渡しただけでは署名しない。** SignAuthnRequest の明示が要る（既定は false）
                c.SignAuthnRequest = true;
            }
            return c;
        }

        /// <summary>IdP のメタデータ（初めての 1 回だけ読む）</summary>
        private async Task<EntityDescriptor> GetIdpAsync()
        {
            if (this._idp != null) { return this._idp; }

            await this._lock.WaitAsync();
            try
            {
                if (this._idp == null)
                {
                    EntityDescriptor e = new EntityDescriptor();
                    await e.ReadIdPSsoDescriptorFromUrlAsync(this._httpClientFactory, new Uri(this._config["SpRp:Saml2:IdPMetadataUri"]));
                    if (e.IdPSsoDescriptor == null)
                    {
                        throw new InvalidOperationException("The IdP metadata has no IDPSSODescriptor.");
                    }
                    this._idp = e;
                }
                return this._idp;
            }
            finally
            {
                this._lock.Release();
            }
        }
    }
}
