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
//* クラス名        ：SignedXml2
//* クラス日本語名  ：SignedXml2クラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/05/20  西野 大介         新規作成
//*  2026/10/19  玄人 幸道         Verifyが署名の対象（referenceId）を突き合わせておらず、
//*                                署名の付け替えが通りえたのを修正。
//*  2026/12/02  玄人 幸道         Verifyが署名の要素を名前（Signature）だけで探しており、接頭辞の付いた
//*                                署名（<dsig:Signature> など）を見つけられなかったのを修正（#739）。
//*  2026/12/09  玄人 幸道         Createの署名のSignedInfoの正規化を、Exclusive C14Nにした（SAML 2.0 Core 5.4.3。#763）。
//*  2026/12/10  玄人 幸道         署名の対象を、ID 属性が一致する文書の中でただ 1 つの要素で探すようにした。以前は XmlLib.GetXmlNodeById
//*                                （入れ子の要素は ID と同じ名前の要素を探す）で探しており、ID と名前が違う入れ子の要素
//*                                （SAML の Response の中の Assertion など）は、署名も検証もできなかった（#769）。
//*  2026/12/11  玄人 幸道         Verifyが DTD を処理せず（XML 爆弾を展開しない）、DTD を含む・読めない XML で false を返すようにした（#770）。
//*  2026/12/11  玄人 幸道         Verifyが、署名の値が Base64 でない XML で FormatException を投げていたのを、false にした（#770 のレビュー）。
//*  2026/12/11  玄人 幸道         Createが、署名を付ける先がただ 1 つに決まらないとき、従来の探し方（XmlLib.GetXmlNodeById：名前で探す）に
//*                                任せていたのを、署名を作らずに CryptographicException にした（XmlLib.GetXmlElementById。#776）。
//*  2026/12/16  玄人 幸道         RSA の鍵が 2048 ビットより短ければ、Create は ArgumentException、Verify は false にした
//*                                （NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。
//*  2026/12/16  玄人 幸道         Verifyに、受ける署名の方式（SignatureMethod）の一覧を渡す版を足した。ダイジェスト（DigestMethod）も、
//*                                一覧の方式のハッシュだけを受ける（渡さない版は従来どおりすべて受ける。#822）。
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Xml;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Xml;

namespace Touryo.Infrastructure.Public.Security.Xml
{
    /// <summary>
    /// SignedXml2
    /// System.Security.Cryptography.Xml.SignedXmlのラッパ
    /// ネストしたXMLの署名・検証処理の問題の確認用コード。
    /// https://gist.github.com/daisukenishino2/69074e571cf89c23cce6d1522abc67e5
    /// </summary>
    public class SignedXml2
    {
        /// <summary>RSA</summary>
        private RSA _rsa = null;

        /// <summary></summary>
        /// <param name="rsa">RSA</param>
        /// <remarks>
        /// **RSA の鍵は 2048 ビット以上**（JwsFactory.MinRsaKeyBits。NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。
        /// 短い鍵は、ここでは断らず、**Create は ArgumentException、Verify は false** にする（検証は、読めない入力と同じく例外にしない。#770）。
        /// 2026/12/16 までは、短い鍵でも署名を作り、検証を通していた。
        /// </remarks>
        public SignedXml2(RSA rsa)
        {
            this._rsa = rsa;
        }

        /// <summary>SignedXml生成メソッド</summary>
        /// <param name="xmlString">Xml文字列</param>
        /// <param name="referenceId">署名対象ノードのID値（「#」は含まない）</param>
        /// <param name="preserveWhitespace">SignedXmlの空白・改行を保持する()・しない(false)</param>
        /// <returns>Signed XmlDocument</returns>
        /// <remarks>正規化の方式は、XmlDocument を受ける版の remarks（Exclusive C14N。#763）。</remarks>
        public XmlDocument Create(string xmlString, string referenceId, bool preserveWhitespace = false)
        {
            // - XmlDocument
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = preserveWhitespace;
            xmlDoc.LoadXml(xmlString);

            return this.Create(xmlDoc, referenceId, preserveWhitespace);
        }

        /// <summary>SignedXml生成メソッド</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="referenceId">署名対象ノードのID値（「#」は含まない）</param>
        /// <param name="preserveWhitespace">SignedXmlの空白・改行を保持する()・しない(false)</param>
        /// <returns>Signed XmlDocument</returns>
        /// <remarks>
        /// **正規化は、SignedInfo・参照の変換とも Exclusive C14N（http://www.w3.org/2001/10/xml-exc-c14n#）。**
        /// SAML 2.0 Core 5.4.3 のとおり（#763）。**2026/12/09 より前は、SignedInfo だけが Inclusive C14N だった**
        /// （SAML2 の応答・POST の要求の署名も同じ）。Exclusive C14N を受けない検証の側は、まず無いが、そうであれば署名を検証できなくなる。
        /// **検証（Verify）は署名に書かれた方式で正規化するので、以前に作った署名も検証できる。**
        ///
        /// **署名を付ける先は、ID 属性が referenceId に一致する、文書の中でただ 1 つの要素**（入れ子でもよい。#769。XmlLib.GetXmlElementById。#776）。
        /// 一致する要素が 0 個か 2 個以上なら、**署名を作らずに CryptographicException** を投げる（Verify も、ID の一致する要素がただ 1 つであることを求める）。
        /// 以前も、署名の参照（#referenceId）を .NET の SignedXml が解決できずに、ほぼ同じ場合に CryptographicException になっていた。
        /// **署名を付ける先がただ 1 つに決まっても、.NET の SignedXml は、接頭辞の無い Id・id・ID の属性でしか参照を解決しない。**
        /// wsu:Id など接頭辞の付いた ID 属性（や iD のような綴り）だけを持つ要素には、署名を作れない（CryptographicException）。
        /// **2026/12/11（#776）より前は**、.NET が解決できて、ID 属性の数え方（ローカル名が id。大文字・小文字を問わない）では 2 個以上になる文書
        /// （`ID="x"` と `wsu:Id="x"` が並ぶなど）で、従来の探し方（XmlLib.GetXmlNodeById：referenceId と同じ名前の要素か、ルート要素の id）に任せており、
        /// NullReferenceException になるか、.NET が署名の参照で指した要素とは別の要素（referenceId と同じ名前の要素）に署名を付けていた。
        /// DTD で ID 型を宣言した属性（id という名前でないもの）も、ID 属性に数えない（以前も、署名を付ける先が見つからずに NullReferenceException だった）。
        /// </remarks>
        public XmlDocument Create(XmlDocument xmlDoc, string referenceId, bool preserveWhitespace = false)
        {
            // **RSA の鍵は 2048 ビット以上**。短ければ、署名を作らずに ArgumentException
            //   （NIST SP 800-131A Rev. 2 3 節 Table 2：2048 ビット未満の RSA で署名を作るのは Disallowed。#828）。
            //   鍵はコンストラクタで受けるので、引数名は書かない
            JwsFactory.RequireAcceptableKeyLength(this._rsa, null);

            // 署名を付ける先（署名の計算より前に決める）
            //   **署名の対象は、ID 属性が一致する、文書の中でただ 1 つの要素**（入れ子でも、ID と名前が違っても見つかる。#769）。
            //   ただ 1 つに決まらなければ、署名を作らない（#776）。以前は従来の探し方（XmlLib.GetXmlNodeById：名前で探す）に任せており、
            //   .NET が署名の参照で指した要素とは別の要素に署名を付けるか、NullReferenceException になりえた
            XmlElement targetNode = XmlLib.GetXmlElementById(xmlDoc, referenceId);
            if (targetNode == null)
            {
                throw new CryptographicException(
                    "The element to sign must be the only element whose ID attribute is '" + referenceId + "'. Found: "
                    + XmlLib.GetElementsById(xmlDoc, referenceId).Length);
            }

            // - SignedXml
            SignedXml signedXml = new SignedXml(xmlDoc);
            signedXml.SigningKey = this._rsa;

            // **SignedInfo の正規化は Exclusive C14N にする。**（SAML 2.0 Core 5.4.3。#763）
            //   以前は SignedXml の既定（Inclusive C14N）のままで、Exclusive C14N しか受けない検証の側
            //   （ITfoxtec.Identity.Saml2 など）が、SAML2 の応答の署名を検証できなかった。
            //   検証の側（Verify・CheckSignature）は、署名に書かれた方式で正規化するので、以前に作った署名も検証できる。
            signedXml.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;

            // Reference要素
            // - 署名対象ノードをポイント
            Reference reference = new Reference("#" + referenceId);
            // - Add Transform
            reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
            // - Add Transform
            reference.AddTransform(new XmlDsigExcC14NTransform());
            // - Add Reference
            signedXml.AddReference(reference);

            // 署名対象ノードのXML署名の生成
            // - 署名の計算
            signedXml.ComputeSignature();
            // - 署名対象ノードのXML署名を
            XmlNode signatureNode = xmlDoc.ImportNode(signedXml.GetXml(), true);
            // - 署名対象ノード直下に追加（署名を付ける先は、冒頭で決めた）
            targetNode.AppendChild(signatureNode);

            // Signed XmlDocumentを返す。
            return xmlDoc;
        }

        /// <summary>SignedXml検証メソッド</summary>
        /// <param name="signedXmlString">SignedXml</param>
        /// <param name="referenceId">署名対象ノードのID値（「#」は含まない）</param>
        /// <param name="preserveWhitespace">SignedXmlの空白・改行を保持する()・しない(false)</param>
        /// <returns>署名の検証結果</returns>
        /// <remarks>
        /// **署名の対象は、ID 属性（Id・ID・id）が referenceId の、文書の中でただ 1 つの要素**（入れ子でもよい。2 つ以上なら false。
        /// 2026/12/10 まで、入れ子の要素は ID と同じ名前の要素を探しており、SAML の Response の中の Assertion などは検証できなかった。#769）。
        /// **署名は、対象ノードの直下の、XML 署名の名前空間（http://www.w3.org/2000/09/xmldsig#）の Signature 要素**。
        /// 接頭辞は問わない（&lt;Signature xmlns="..."&gt; も &lt;dsig:Signature&gt; も読む。2026/12/02 まで、接頭辞の付いた署名は false だった。#739）。
        ///
        /// **DTD（&lt;!DOCTYPE ...&gt;）を含む XML・読めない XML は false**（例外を投げない。XmlLib.LoadXmlWithoutDtd で読む）。
        /// 2026/12/11 まで、DTD を処理して実体を .NET の上限まで展開し（XML 爆弾）、読めない XML では XmlException を投げていた。
        /// DTD を含む XML は、署名が正しくても false になる（#770）。
        /// **RSA の鍵が 2048 ビットより短ければ false**（NIST SP 800-131A Rev. 2 3 節 Table 2。SAML のメッセージは、その場で作られたもので、
        /// 保存した署名を確かめる Legacy use に当たらない。#828）。2026/12/16 までは、短い鍵でも検証を通していた。
        /// 署名の要素（Signature）の中身が壊れている・解釈できないときも false（CryptographicException・XmlException・FormatException を受け止める。
        /// 2026/12/11 までは、署名の値が Base64 でないと FormatException を投げていた）。
        /// **署名の方式（SignatureMethod・DigestMethod）は限らない**（rsa-sha1・sha1 も受ける）。限るなら、signatureMethods を受ける版を使う（#822）。
        /// </remarks>
        public bool Verify(string signedXmlString, string referenceId, bool preserveWhitespace = false)
        {
            return this.Verify(signedXmlString, referenceId, null, preserveWhitespace);
        }

        /// <summary>SignedXml検証メソッド（受ける署名の方式を限る版）</summary>
        /// <param name="signedXmlString">SignedXml</param>
        /// <param name="referenceId">署名対象ノードのID値（「#」は含まない）</param>
        /// <param name="signatureMethods">
        /// 受ける署名の方式（SignatureMethod の URI。SignedXml.XmlDsigRSASHA256Url など）。
        /// **null なら限らない**（signatureMethods を受けない版と同じ）。
        /// </param>
        /// <param name="preserveWhitespace">SignedXmlの空白・改行を保持する()・しない(false)</param>
        /// <returns>署名の検証結果</returns>
        /// <remarks>
        /// 自由に利用できる（#822）。ほかは signatureMethods を受けない版の remarks と同じ。
        /// - **SignedInfo の SignatureMethod が signatureMethods に無ければ false**（検証しない）
        /// - **Reference の DigestMethod は、signatureMethods の方式のハッシュ（rsa-sha256 なら sha256）に当たるものだけを受ける**。
        ///   rsa-sha1 を並べたときだけ sha1 のダイジェストを受ける（SHA-1 の衝突は、ダイジェストの側にも当たる）。
        ///   ハッシュが分かるのは RSA（PKCS#1 v1.5）の rsa-sha1・rsa-sha256・rsa-sha384・rsa-sha512（RFC 9231 2.3.2〜2.3.4）。
        ///   それ以外の方式だけを並べると、どのダイジェストも受けないので false になる
        /// - SAML の HTTP-POST の検証（SAML2Bindings.VerifyPost）は、既定で rsa-sha256・384・512 を渡す（HTTP-Redirect の SigAlg と揃える）
        /// </remarks>
        public bool Verify(string signedXmlString, string referenceId, string[] signatureMethods, bool preserveWhitespace = false)
        {
            try
            {
                // 初期処理
                // - XmlDocument
                //   **DTD を処理しない**（実体の展開・外部の資源の解決をしない。#770）。署名を確かめる前に読むので、誰の入力でも届く
                XmlDocument xmlDoc = XmlLib.LoadXmlWithoutDtd(signedXmlString, preserveWhitespace);

                // 署名の付け替え（XML Signature Wrapping）対策。
                // ＜なぜ要るか＞
                //   CheckSignature は「Reference（#id）が指す要素が、その鍵で署名されている」ことしか見ない。
                //   どの要素が署名されたか（referenceId）と、呼び出し側が消費する要素が一致することは、
                //   ここで突き合わせないと保証されない。一致を見ないと、別途正当に署名された要素を
                //   残したまま消費側を差し替えても、検証が通ってしまう。
                //
                // referenceId の id を持つ要素が、文書内でちょうど 1 つであること。それを署名の対象（targetNode）にする。
                //   同じ id が複数あると、CheckSignature は targetNode とは別の要素を検証しうる。
                //   **以前は XmlLib.GetXmlNodeById で探しており、入れ子の要素は「ID と同じ名前の要素」を探していた**ので、
                //   ID と名前が違う入れ子の要素（SAML の Response の中の Assertion など）は、正しく署名されていても false だった（#769）
                XmlElement[] byId = XmlLib.GetElementsById(xmlDoc, referenceId);
                if (byId.Length != 1) return false;
                XmlElement targetNode = byId[0];

                // 署名ノードの直下のSignatureを取り出して、signedXml.LoadXmlする。
                // **名前空間（xmldsig）と局所名で探す**（接頭辞は書き手が決める別名。Keycloak は <dsig:Signature> と書く。#739）。
                //   名前だけで探すと、接頭辞の付いた署名は見つからず、正しい署名でも false になっていた。
                XmlElement signatureElement = targetNode["Signature", SignedXml.XmlDsigNamespaceUrl];
                if (signatureElement == null) return false;

                SignedXml signedXml = new SignedXml(xmlDoc);
                signedXml.LoadXml(signatureElement);

                // 署名が、検証対象ノードちょうど 1 つ（#referenceId）を指していること。
                if (signedXml.SignedInfo.References.Count != 1) return false;
                Reference reference = signedXml.SignedInfo.References[0] as Reference;
                if (reference == null || reference.Uri != "#" + referenceId) return false;

                // **受ける署名の方式**（SignatureMethod と、Reference の DigestMethod。一覧を渡したときだけ。#822）
                if (signatureMethods != null && !SignedXml2.IsAllowedMethod(signedXml, signatureMethods))
                {
                    return false;
                }

                // **RSA の鍵は 2048 ビット以上**。短ければ、検証せずに false（例外にしない。#828）
                if (!SignedXml2.HasAcceptableKey(this._rsa))
                {
                    return false;
                }

                // XML検証
                return signedXml.CheckSignature(this._rsa);
            }
            catch (XmlException)
            {
                // DTD を含む・整形式でない XML は、検証失敗として扱う（例外を投げない。#770）。
                return false;
            }
            catch (CryptographicException)
            {
                // 署名が壊れている・解釈できない場合は、検証失敗として扱う（例外を投げない）。
                return false;
            }
            catch (FormatException)
            {
                // 署名の値（SignatureValue・DigestValue）が Base64 でない場合も、検証失敗として扱う（例外を投げない）。
                //   2026/12/11 までは、SignedXml.LoadXml の FormatException がそのまま出ていた（#770 のレビューで見つけた）
                return false;
            }
        }

        /// <summary>署名の方式（SignatureMethod）から、そのハッシュのダイジェストの方式（DigestMethod）への対応（#822）</summary>
        /// <remarks>RSA（PKCS#1 v1.5）だけ（RFC 9231 2.3.2〜2.3.4・XML Signature 1.0 6.4.2）。</remarks>
        private static readonly Dictionary<string, string> DigestOfSignatureMethod = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { SignedXml.XmlDsigRSASHA1Url, SignedXml.XmlDsigSHA1Url },
            { SignedXml.XmlDsigRSASHA256Url, SignedXml.XmlDsigSHA256Url },
            { SignedXml.XmlDsigRSASHA384Url, SignedXml.XmlDsigSHA384Url },
            { SignedXml.XmlDsigRSASHA512Url, SignedXml.XmlDsigSHA512Url },
        };

        /// <summary>署名の方式（SignatureMethod）と、Reference のダイジェストの方式（DigestMethod）が、受ける方式か（#822）</summary>
        /// <param name="signedXml">SignedXml（LoadXml の後）</param>
        /// <param name="signatureMethods">受ける署名の方式</param>
        /// <returns>受けるなら true</returns>
        private static bool IsAllowedMethod(SignedXml signedXml, string[] signatureMethods)
        {
            if (Array.IndexOf(signatureMethods, signedXml.SignedInfo.SignatureMethod) == -1)
            {
                return false;
            }

            // ダイジェストは、受ける署名の方式のハッシュに当たるものだけ
            HashSet<string> digests = new HashSet<string>(StringComparer.Ordinal);
            foreach (string signatureMethod in signatureMethods)
            {
                string digest;
                if (signatureMethod != null && SignedXml2.DigestOfSignatureMethod.TryGetValue(signatureMethod, out digest))
                {
                    digests.Add(digest);
                }
            }

            foreach (object o in signedXml.SignedInfo.References)
            {
                Reference reference = o as Reference;
                if (reference == null || !digests.Contains(reference.DigestMethod))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>RSA の鍵が、求められる長さ（JwsFactory.MinRsaKeyBits）を満たすか（#828）</summary>
        /// <param name="rsa">RSA（null は、ここでは断らない。CheckSignature に任せる）</param>
        /// <returns>満たすなら true</returns>
        private static bool HasAcceptableKey(RSA rsa)
        {
            return rsa == null || JwsFactory.HasAcceptableKeyLength(rsa.ExportParameters(false));
        }
    }
}
