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
//* クラス名        ：RsaAndDsaCmnFunc
//* クラス日本語名  ：RsaAndDsaCmnFuncクラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/12/25  西野 大介         新規作成
//*  2018/11/09  西野 大介         RSAOpenSsl、DSAOpenSsl、HashAlgorithmName対応
//*  2019/01/29  西野 大介         X.509対応（JWE（RSAES-OAEP and AES GCM）対応
//*  2019/06/12  西野 大介         constructorのX509KeyStorageFlagsの既定値を変更
//*  2026/10/18  玄人 幸道         GetPublicKey：net10.0 で DSA の証明書の公開鍵を読めないのを修正（#626）
//*  2026/10/18  玄人 幸道         CreateDigitalSignSP：生成する ECDSA（CNG）の鍵を、平文でエクスポートできるようにした（#627）
//*  2026/10/18  玄人 幸道         CreateCryptographySP：RsaCng の指定が効かないのを修正（#628。RsaCsp は .NET では既定の実装に読み替える）
//*  2026/10/19  玄人 幸道         CreateDigitalSignSP：DsaOpenSsl_SHA256 が SHA1 になっていたのを修正（#631）
//*  2026/12/02  玄人 幸道         CreateDigitalSignSP：ECDsaOpenSsl_* を Linux 以外で渡すと、鍵を作らずに null を返していたのを、NotImplementedException にした（#729）
//*  2026/12/07  玄人 幸道         鍵を渡さずに作る RSA の鍵を 2048 ビット（DefaultRsaKeySize）にした。CreateDigitalSignSP・CreateCryptographySP（RsaCsp）・RsaFactory（#755）
//*  2026/12/13  玄人 幸道         CreateCryptographySP：summary の「対称」を「非対称」に直し、RsaOpenSsl がその環境の既定の実装を返すことを remarks に書いた（#786）
//*  2026/12/29  玄人 幸道         セキュリティの規則のアナライザ（AnalysisModeSecurity=All）の警告を、理由を書いて抑えた（#862）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security
{
    /// <summary>
    /// AsymmetricAlgorithmCmnFuncクラス
    /// - RSACryptoServiceProvider:
    ///   MD5, SHA1, SHA256, SHA384, SHA512
    /// - DSACryptoServiceProvider:SHA1
    /// だけ、サポート。
    /// </summary>
    public class AsymmetricAlgorithmCmnFunc
    {
        /// <summary>鍵を渡さずに作る RSA の鍵の長さ（ビット）</summary>
        /// <remarks>
        /// 自由に利用できる。RFC 7518 3.3・3.5（署名）・4.2・4.3（鍵の暗号化）：「A key of size 2048 bits or larger MUST be used」。
        /// RSACryptoServiceProvider と net48 の RSA.Create() の既定は 1024 なので、明示する（#755）。
        /// </remarks>
        public const int DefaultRsaKeySize = 2048;

        #region GetKey

        /// <summary>GetPublicKey</summary>
        /// <param name="x509Key">X509Certificate2</param>
        /// <returns>PublicKey</returns>
        /// <exception cref="NotSupportedException"></exception>
        public static AsymmetricAlgorithm GetPublicKey(X509Certificate2 x509Key)
        {
            switch (x509Key.PublicKey.Oid.FriendlyName.ToUpper())
            {
                case "RSA":
                    return x509Key.GetRSAPublicKey();

                case "DSA":
#if NETSTD
                    // X509Certificate2.GetDSAPublicKey() は、Windows で 2048 ビットの
                    // DSA 証明書を「プロバイダーの公開キーは無効です」で読めない（#626）。
                    // PublicKey（SubjectPublicKeyInfo）からなら読めるので、こちらを使う。
                    return x509Key.PublicKey.GetDSAPublicKey();
#else
                    return x509Key.GetDSAPublicKey();
#endif

                case "ECC":
                case "ECDSA":
                    return x509Key.GetECDsaPublicKey();
#if NETSTD
                case "ECDH":
                    return x509Key.GetECDiffieHellmanPublicKey();
#endif
                default:
                    return null;
            }
        }

        /// <summary>GetPrivateKey</summary>
        /// <param name="x509Key">X509Certificate2</param>
        /// <returns>PrivateKey</returns>
        /// <exception cref="NotSupportedException"></exception>
        public static AsymmetricAlgorithm GetPrivateKey(X509Certificate2 x509Key)
        {
            if (x509Key.HasPrivateKey)
            {
                switch (x509Key.PublicKey.Oid.FriendlyName.ToUpper())
                {
                    case "RSA":
                        return x509Key.GetRSAPrivateKey();

                    case "DSA":
                        return x509Key.GetDSAPrivateKey();

                    case "ECC":
                    case "ECDSA":
                        return x509Key.GetECDsaPrivateKey();
#if NETSTD
                    case "ECDH":
                        return x509Key.GetECDiffieHellmanPrivateKey();
#endif
                    default:
                        return null;
                }
            }
            else
            {
                return null;
            }   
        }

#endregion

        #region Simple factories
        /// <summary>RsaFactory</summary>
        /// <returns>RSA</returns>
        /// <remarks>鍵の長さは DefaultRsaKeySize（2048）。net48 の RSA.Create() の既定（1024）に頼らない（#755）。</remarks>
        public static RSA RsaFactory()
        {
            // ハンドリングをRSA（ベースの型に）に変更したので行けるハズ
            return AsymmetricAlgorithmCmnFunc.CreateDefaultRsa();
        }

        /// <summary>RSA.Create() と同じ型で、DefaultRsaKeySize（2048）の鍵を作る</summary>
        /// <returns>RSA</returns>
        /// <remarks>
        /// **net48 の RSA.Create(int) は RSACng を返す**（引数の無い RSA.Create() は RSACryptoServiceProvider）ので、
        /// net48 では RSACryptoServiceProvider を鍵の長さを付けて作り、型を変えない（#628 の約束。#755）。
        /// **.NET では RSA.Create() のままにする。** 既定が 2048 ビットで（単体テストで確かめる）、鍵は使うまで作らない。
        /// RsaFactory は、作った直後に ImportParameters で鍵を差し替える使い方が多く（RsaPublicKeyConverter など）、
        /// 長さを付けた版で実装によって鍵を先に作られると、無駄に遅くなるため（#755 のレビューの指摘）。
        /// </remarks>
        private static RSA CreateDefaultRsa()
        {
#if NETSTD
            return RSA.Create();
#else
            return new RSACryptoServiceProvider(AsymmetricAlgorithmCmnFunc.DefaultRsaKeySize);
#endif
        }

        /// <summary>DsaFactory</summary>
        /// <returns>DSA</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        public static DSA DsaFactory()
        {
            // ハンドリングをDSA（ベースの型に）に変更したので行けるハズ
            return DSA.Create();
        }

        /// <summary>CreateSameKeySizeSP</summary>
        /// <param name="aa1">AsymmetricAlgorithm</param>
        /// <returns>AsymmetricAlgorithm(RSA or DSA)</returns>
        public static AsymmetricAlgorithm CreateSameKeySizeSP(AsymmetricAlgorithm aa1)
        {
            AsymmetricAlgorithm aa2 = (AsymmetricAlgorithm)Activator.CreateInstance(aa1.GetType());
            aa2.KeySize = aa1.KeySize;
            return aa2;
        }

        #endregion

        #region CreateCryptographySP

        /// <summary>非対称アルゴリズム暗号化サービスプロバイダ生成</summary>
        /// <param name="easa">EnumASymmetricAlgorithm</param>
        /// <param name="certificateFilePath">X.509証明書(*.pfx, *.cer)へのパス</param>
        /// <param name="password">パスワード</param>
        /// <param name="flag">X509KeyStorageFlags</param>
        /// <returns>AsymmetricAlgorithm</returns>
        /// <remarks>
        /// **RsaOpenSsl は、その環境の既定の RSA の実装を返す**（RSAOpenSsl.Create() は親の RSA.Create() である。#786）。
        /// Linux では OpenSSL の実装になるが、Windows では CNG（BCrypt）、macOS では Apple の実装で、OpenSSL ではない。
        /// RSAOpenSsl の型は Windows では作れない（PlatformNotSupportedException）ので、RsaCng（#628）のように型を寄せていない。
        /// net48 には RsaOpenSsl の分岐が無く、null を返す。
        /// </remarks>
        public static AsymmetricAlgorithm CreateCryptographySP(
            EnumASymmetricAlgorithm easa, string certificateFilePath = "", string password = "",
            X509KeyStorageFlags flag = X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet)
        {
            AsymmetricAlgorithm asa = null;

            if (easa == EnumASymmetricAlgorithm.X509)
            {
                // X.509対応
#if NETSTD
                X509Certificate2 x509Key = null;

                if (string.IsNullOrEmpty(password))
                {
                    x509Key = X509CertificateLoader.LoadCertificateFromFile(certificateFilePath);
                }
                else
                {
                    x509Key = X509CertificateLoader.LoadPkcs12FromFile(certificateFilePath, password, flag);
                }
#else
                X509Certificate2 x509Key = new X509Certificate2(certificateFilePath, password, flag);
#endif

                if (string.IsNullOrEmpty(password))
                {
                    //asa = x509Key.PublicKey.Key;
                    asa = AsymmetricAlgorithmCmnFunc.GetPublicKey(x509Key);
                }
                else
                {
                    //asa = x509Key.PrivateKey; 
                    asa = AsymmetricAlgorithmCmnFunc.GetPrivateKey(x509Key);
                }
            }
            else
            {
                // **RSACryptoServiceProvider.Create() / RSACng.Create() は、親の RSA.Create() である。**（#628）
                //   派生クラス名で呼んでも既定の実装を返すので、指定が効いていなかった
                //   （net48 の RsaCng が RSACryptoServiceProvider になり、OAEP-SHA256 が使えなかった）。
                if (easa == EnumASymmetricAlgorithm.RsaCsp)
                {
                    // RSACryptoServiceProviderサービスプロバイダ
                    // **RSA.Create() のままにする。**（#628）
                    //   net48 では RSA.Create() が RSACryptoServiceProvider を返すので、指定どおりになる。
                    //   .NET では、その環境の既定の実装（Windows は CNG、Linux は OpenSSL）に読み替える。
                    //   .NET の RSACryptoServiceProvider は互換のための古い型で、OAEP-SHA256 などを持たない。
                    //   寄せると、いま動いている呼び出しが例外になる。
                    // **鍵は DefaultRsaKeySize（2048）**（net48 の既定は 1024 なので明示する。.NET はもとから 2048。RFC 7518 4.2・4.3。#755）
                    asa = AsymmetricAlgorithmCmnFunc.CreateDefaultRsa();
                }
                else if (easa == EnumASymmetricAlgorithm.RsaCng)
                {
                    // RSACngサービスプロバイダ
#if NETSTD
                    // CNG は Windows だけ。Windows 以外は、これまでどおり既定の実装（OpenSSL）にする
                    // （例外にすると、いま Linux で動いている呼び出しが動かなくなる）。
                    asa = OperatingSystem.IsWindows() ? new RSACng() : RSA.Create();
#else
                    asa = new RSACng();
#endif
                }
#if NETSTD
                else if (easa == EnumASymmetricAlgorithm.RsaOpenSsl)
                {
                    // RSAOpenSslサービスプロバイダ
                    // **RSAOpenSsl.Create() は親の RSA.Create() で、その環境の既定の実装を返す**（Windows は CNG。#786）。
                    //   new RSAOpenSsl() は Windows で PlatformNotSupportedException になるので、型を寄せない（remarks）
                    asa = RSAOpenSsl.Create(); // devps(1703)
                }
#endif
            }
            return asa;
        }

        #endregion

        #region CreateDigitalSignSP
        /// <summary>署名・検証サービスプロバイダの生成</summary>
        /// <param name="eaa">EnumDigitalSignAlgorithm</param>
        /// <param name="aa">
        /// AsymmetricAlgorithm
        /// - RSACryptoServiceProvider
        /// - DSACryptoServiceProvider
        /// </param>
        /// <param name="ha">
        /// HashAlgorithm
        /// </param>
        /// <remarks>
        /// ECDsaOpenSsl_* は net10.0 の Linux だけで鍵を作る（ECDsaOpenSsl は、.NET 10 から macOS では使えない）。
        /// **2026/12/02 から、それ以外の OS（Windows を含む）では NotImplementedException**（#729）。それまでは、鍵を作らずに aa を null で返していた。
        /// </remarks>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        public static void CreateDigitalSignSP(
            EnumDigitalSignAlgorithm eaa, out AsymmetricAlgorithm aa, out HashAlgorithm ha)
        {
#pragma warning disable CA1416 // アルゴリズム名で暗喩的に振り分けるため。
            aa = null;
            ha = null;

            // 公開鍵・暗号化サービスプロバイダ
            if (eaa == EnumDigitalSignAlgorithm.Rsa_MD5
                || eaa == EnumDigitalSignAlgorithm.Rsa_SHA1
                || eaa == EnumDigitalSignAlgorithm.Rsa_SHA256
                || eaa == EnumDigitalSignAlgorithm.Rsa_SHA384
                || eaa == EnumDigitalSignAlgorithm.Rsa_SHA512)
            {
                // RSACryptoServiceProviderサービスプロバイダ
                // **鍵の長さは DefaultRsaKeySize（2048）と明示する**（既定は 1024。RFC 7518 3.3。#755）
                aa = new RSACryptoServiceProvider(AsymmetricAlgorithmCmnFunc.DefaultRsaKeySize);

                switch (eaa)
                {
                    case EnumDigitalSignAlgorithm.Rsa_MD5:
                        ha = MD5.Create();
                        break;
                    case EnumDigitalSignAlgorithm.Rsa_SHA1:
                        ha = SHA1.Create();
                        break;
                    case EnumDigitalSignAlgorithm.Rsa_SHA256:
                        ha = SHA256.Create();
                        break;
                    case EnumDigitalSignAlgorithm.Rsa_SHA384:
                        ha = SHA384.Create();
                        break;
                    case EnumDigitalSignAlgorithm.Rsa_SHA512:
                        ha = SHA512.Create();
                        break;
                }
            }
#if NETSTD
            /*
            else if (eaa == EnumDigitalSignAlgorithm.RsaOpenSsl_MD5
                || eaa == EnumDigitalSignAlgorithm.RsaOpenSsl_SHA1
                || eaa == EnumDigitalSignAlgorithm.RsaOpenSsl_SHA256
                || eaa == EnumDigitalSignAlgorithm.RsaOpenSsl_SHA384
                || eaa == EnumDigitalSignAlgorithm.RsaOpenSsl_SHA512)
            {
                // RSAOpenSslサービスプロバイダ
                aa = new RSAOpenSsl();

                switch (eaa)
                {
                    case EnumDigitalSignAlgorithm.RsaOpenSsl_MD5:
                        ha = MD5.Create();
                        break;
                    case EnumDigitalSignAlgorithm.RsaOpenSsl_SHA1:
                        ha = SHA1.Create();
                        break;
                    case EnumDigitalSignAlgorithm.RsaOpenSsl_SHA256:
                        ha = SHA256.Create();
                        break;
                    case EnumDigitalSignAlgorithm.RsaOpenSsl_SHA384:
                        ha = SHA384.Create();
                        break;
                    case EnumDigitalSignAlgorithm.RsaOpenSsl_SHA512:
                        ha = SHA512.Create();
                        break;
                }
            }
            */
#endif
            else if (eaa == EnumDigitalSignAlgorithm.DsaCSP_SHA1)
            {
                // DSACryptoServiceProvider
                aa = new DSACryptoServiceProvider();
                ha = SHA1.Create();
            }
            
#if NETSTD
            else if (eaa == EnumDigitalSignAlgorithm.DsaOpenSsl_SHA256)
            {
                // DSAOpenSslサービスプロバイダ
                aa = new DSAOpenSsl();

                // 名前どおり SHA-256 にする（#631）。
                // 2026/10/19 まで、列挙値の名前（以前は DsaOpenSsl_SHA1）だけを変えた名残で SHA1 になっていた。
                ha = SHA256.Create();
            }
#endif
            else if (
                eaa == EnumDigitalSignAlgorithm.ECDsaCng_P256
                || eaa == EnumDigitalSignAlgorithm.ECDsaCng_P384
                || eaa == EnumDigitalSignAlgorithm.ECDsaCng_P521)
            {
                // ECDsaCngはCngKeyが土台で、
                // ECDsaCng生成後にオプションとして設定するのではなく
                // CngKeyの生成時にCngAlgorithmの指定が必要であるもよう。
                CngAlgorithm cngAlgorithm = null;
                switch (eaa)
                {
                    case EnumDigitalSignAlgorithm.ECDsaCng_P256:
                        cngAlgorithm = CngAlgorithm.ECDsaP256;
                        break;
                    case EnumDigitalSignAlgorithm.ECDsaCng_P384:
                        cngAlgorithm = CngAlgorithm.ECDsaP384;
                        break;
                    case EnumDigitalSignAlgorithm.ECDsaCng_P521:
                        cngAlgorithm = CngAlgorithm.ECDsaP521;
                        break;
                }
                // 平文でのエクスポートを許す鍵にする（#627）。
                // 既定の CngKey はこれを許さず、JWS_ES*_Param.ECDsaPrivateParameters など、
                // 生成した秘密鍵を ECParameters として取り出す処理が例外になっていた。
                // この鍵はプロセスの中で生成する一時的な鍵で、取り出せることが前提の API である。
                aa = new ECDsaCng(CngKey.Create(cngAlgorithm, null,
                    new CngKeyCreationParameters() { ExportPolicy = CngExportPolicies.AllowPlaintextExport }));
                ha = null; // ハッシュ無し
            }
#if NETSTD
            else if (
                eaa == EnumDigitalSignAlgorithm.ECDsaOpenSsl_P256
                || eaa == EnumDigitalSignAlgorithm.ECDsaOpenSsl_P384
                || eaa == EnumDigitalSignAlgorithm.ECDsaOpenSsl_P521)
            {
                ECCurve eCCurve = ECCurve.NamedCurves.nistP256;
                ECParameters eCParameters;
                ECDsa eCDsa = null;
                ECDsaOpenSsl eCDsaOpenSsl = null;

                switch (eaa)
                {
                    case EnumDigitalSignAlgorithm.ECDsaOpenSsl_P256:
                        eCCurve = ECCurve.NamedCurves.nistP256;
                        break;
                    case EnumDigitalSignAlgorithm.ECDsaOpenSsl_P384:
                        eCCurve = ECCurve.NamedCurves.nistP384;
                        break;
                    case EnumDigitalSignAlgorithm.ECDsaOpenSsl_P521:
                        eCCurve = ECCurve.NamedCurves.nistP521;
                        break;
                }

                // https://qiita.com/yoship1639/items/6dd0cc8623d7f3969d78
                if (OperatingSystem.IsLinux()) //(Environment.OSVersion.Platform == PlatformID.Unix)
                {
                    eCDsa = ECDsa.Create(); // ECDsaOpenSslと思われる。
                    eCDsa.GenerateKey(eCCurve);
                    eCParameters = eCDsa.ExportParameters(true);
                    eCDsaOpenSsl = new ECDsaOpenSsl(eCParameters.Curve);
                    eCDsaOpenSsl.ImportParameters(eCParameters);
                }
                else
                {
                    // ECDsaOpenSsl は Linux だけ（.NET 10 から macOS では使えない）。
                    // 2026/12/02 まで、鍵を作らずに null を返していた（#729）。
                    throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
                }

                aa = eCDsaOpenSsl;
                ha = null; // ハッシュ無し
            }
#endif
            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT,
                    "EnumDigitalSignAlgorithm parameter is incorrect.");
            }
#pragma warning restore CA1416
        }
        #endregion
    }
}
