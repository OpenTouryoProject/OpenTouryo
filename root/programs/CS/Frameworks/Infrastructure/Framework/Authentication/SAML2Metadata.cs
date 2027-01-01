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
//* クラス名        ：SAML2Metadata
//* クラス日本語名  ：相手（IdP）の SAML2 メタデータを読む
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の C）
//*  2026/10/22  玄人 幸道         取得を OAuth2AndOIDCClient.GetStringAsync に変えた（GetJwkSetAsync の代用をやめた）
//*  2026/10/22  玄人 幸道         XPath・接頭辞・属性名の直書きを SAML2Const に寄せた
//*  2026/10/22  玄人 幸道         設定（SpRp_Saml2MetadataUri / SpRp_Saml2EntityId）を読む版を追加
//*  2026/10/30  玄人 幸道         remarks に、use の無い KeyDescriptor の根拠（Errata E62）を書き足した（#640）
//*  2026/11/20  玄人 幸道         GetAsync に、取りに行く HttpClient を指定できる版を追加（#719）
//*  2026/12/17  玄人 幸道         GetAsync が、https（かループバックの http）でない URL からは取らなくなったことを remarks に書いた（SAML Metadata 4。#811）
//*  2026/12/17  玄人 幸道         メタデータの署名を確かめる GetSignedAsync・ParseSigned を追加（SAML Metadata 4.3.3.2。#801）
//*  2026/12/17  玄人 幸道         validUntil・cacheDuration に従って保持し、validUntil の過ぎたメタデータを読まないようにした（SAML Metadata 4.3.1。#802）
//*  2027/01/01  玄人 幸道         GetAsync が、リダイレクトを辿った応答と 2xx でない応答を、取れなかったときと同じく扱うことを remarks に書いた（#888）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Xml;

using Touryo.Infrastructure.Public.Security.Xml;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>相手（IdP）の SAML2 メタデータを読む</summary>
    /// <remarks>
    /// SAML2Client は要求を作る側だけで、相手のメタデータを読む側が無かった（#634）。
    /// 自分のメタデータを作るのは SAML2Bindings.CreateMetadata である。
    ///
    /// **期待する entityID を必ず受け取る。** メタデータの entityID と違えば、何も返さない。
    /// どこから引いた値かを、期待する相手に結び付けるためである。
    /// GetAsync・Parse は、メタデータの署名を検証しない（信頼の根拠は TLS と、この entityID の照合だけ）。
    /// **署名を確かめるなら、署名者の鍵を受ける GetSignedAsync・ParseSigned を使う**（SAML Metadata 4.3.3.2。#801）。
    ///
    /// 引けなければ null を返し、例外にしない（呼び出し側が設定の値に倒せるように）。
    /// 取得は OAuth2AndOIDCClient の HttpClient で行い、URL を鍵にしてキャッシュする。
    /// </remarks>
    public class SAML2Metadata
    {
        #region 結果

        /// <summary>entityID</summary>
        public string EntityId { get; private set; }

        /// <summary>SingleSignOnService（HTTP-Redirect）の Location（無ければ空文字）</summary>
        public string SsoRedirectLocation { get; private set; }

        /// <summary>SingleSignOnService（HTTP-POST）の Location（無ければ空文字）</summary>
        public string SsoPostLocation { get; private set; }

        /// <summary>署名用の証明書（base64 の DER。並んでいる順）</summary>
        /// <remarks>
        /// 鍵のロールオーバー中は 2 本以上並ぶ（新旧）ので、一覧で持つ。
        /// use="signing" と、use の無い KeyDescriptor（どちらにも使える。Metadata 2.4.1.1、SAML 2.0 Errata の E62）を採る。
        /// </remarks>
        public List<string> SigningCertificates { get; private set; }

        /// <summary>取得した時刻（UTC）</summary>
        public DateTime FetchedAt { get; private set; }

        /// <summary>メタデータの validUntil（UTC。無ければ null）</summary>
        /// <remarks>
        /// 根の EntityDescriptor と IDPSSODescriptor に在るもののうち、最も早いもの（SAML Metadata 2.0 2.3.2・2.4.1。#802）。
        /// これが過ぎたメタデータは、Parse・ParseSigned が読まない（null）。
        /// </remarks>
        public DateTime? ValidUntil { get; private set; }

        /// <summary>メタデータの cacheDuration（無ければ null）</summary>
        /// <remarks>
        /// 根の EntityDescriptor と IDPSSODescriptor に在るもののうち、最も短いもの（SAML Metadata 2.0 2.3.2・2.4.1。#802）。
        /// 月は 28 日、年は 365 日として数える（暦の長さを超えないよう、短い側に倒す）。
        /// FetchedAt からこの長さを過ぎたら、キャッシュを使わない（SAML Metadata 2.0 4.3.1）。
        /// </remarks>
        public TimeSpan? CacheDuration { get; private set; }

        /// <summary>メタデータ自身が決める、保持してよい期限（UTC）</summary>
        /// <returns>FetchedAt ＋ CacheDuration と ValidUntil の早い方（どちらも無ければ null）</returns>
        private DateTime? Expiry()
        {
            DateTime? expiry = this.ValidUntil;

            if (this.CacheDuration.HasValue)
            {
                // 長すぎる cacheDuration は、DateTime の上限で止める
                DateTime byDuration = (DateTime.MaxValue - this.FetchedAt <= this.CacheDuration.Value)
                    ? DateTime.MaxValue : this.FetchedAt + this.CacheDuration.Value;

                if (!expiry.HasValue || byDuration < expiry.Value)
                {
                    expiry = byDuration;
                }
            }

            return expiry;
        }

        /// <summary>メタデータ自身が決める期限を過ぎたか（SAML Metadata 2.0 4.3.1）</summary>
        /// <param name="now">DateTime（UTC）</param>
        /// <returns>過ぎたら true（期限が無ければ false）</returns>
        private bool IsExpired(DateTime now)
        {
            DateTime? expiry = this.Expiry();
            return expiry.HasValue && expiry.Value <= now;
        }

        /// <summary>署名用の証明書から、検証鍵（RSA）を全部作る</summary>
        /// <returns>RSA の一覧（並んでいる順。読めないものは飛ばす）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// SAML2 の署名には kid に当たるものが無い（KeyInfo は任意）ので、
        /// どの鍵で署名されたかは応答から分からない。ロールオーバー中は全部試すこと
        /// （SAML2Client.VerifyResponseWithReason は一覧を受ける）。
        /// </remarks>
        public List<RSA> GetSigningKeys()
        {
            List<RSA> keys = new List<RSA>();

            foreach (string base64 in this.SigningCertificates)
            {
                RSA rsa = SAML2Metadata.ToRsa(base64);

                if (rsa != null)
                {
                    keys.Add(rsa);
                }
            }

            return keys;
        }

        /// <summary>署名用の証明書のうち、最初の 1 本から検証鍵（RSA）を作る</summary>
        /// <returns>RSA（作れなければ null）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public RSA GetFirstSigningKey()
        {
            List<RSA> keys = this.GetSigningKeys();
            return (keys.Count == 0) ? null : keys[0];
        }

        #endregion

        #region キャッシュ

        /// <summary>取得したメタデータ（鍵はメタデータの URL）</summary>
        private static readonly Dictionary<string, SAML2Metadata> _cache = new Dictionary<string, SAML2Metadata>();

        /// <summary>_cache の排他</summary>
        private static readonly object _lock = new object();

        /// <summary>キャッシュの有効期間</summary>
        private static TimeSpan _cacheLifetime = TimeSpan.FromHours(1);

        /// <summary>キャッシュの有効期間（既定 1 時間）</summary>
        /// <remarks>
        /// 自由に利用できる。プロセス全体に効く。
        /// **これと、メタデータの cacheDuration（取得した時刻から）・validUntil のうち、最も早く来たときに取り直す**（SAML Metadata 2.0 4.3.1。#802）。
        /// 取り直しに失敗したときは、**メタデータ自身の期限（cacheDuration・validUntil の早い方）までは**、前に取れたものを使い続ける。過ぎたら null。
        /// メタデータに cacheDuration も validUntil も無ければ（根の要素には、どちらかが要る。2.3.2）、期限なく使い続ける（従来どおり）。
        /// 2026/12/17 までは、メタデータの cacheDuration・validUntil を読まず、取り直しに失敗したら期限なく使い続けていた（#802）。
        /// </remarks>
        public static TimeSpan CacheLifetime
        {
            get { return SAML2Metadata._cacheLifetime; }
            set { SAML2Metadata._cacheLifetime = value; }
        }

        /// <summary>キャッシュを消す</summary>
        /// <remarks>自由に利用できる（鍵の入れ替えを即座に反映したいとき、試験など）。</remarks>
        public static void Clear()
        {
            lock (SAML2Metadata._lock)
            {
                SAML2Metadata._cache.Clear();
            }
        }

        #endregion

        #region 取得・解析

        /// <summary>設定の SpRp_Saml2MetadataUri からメタデータを読む（キャッシュを使う）</summary>
        /// <returns>SAML2Metadata（引けなければ null。設定が空でも null）</returns>
        /// <remarks>
        /// 自由に利用できる。GetAsync(metadataUrl, expectedEntityId) に、
        /// CmnClientParams.SpRp_Saml2MetadataUri と CmnClientParams.SpRp_Saml2EntityId を渡す。
        /// 相手が 1 つの配備向け。相手が複数なら、URL と entityID を受ける版を使う。
        /// </remarks>
        public static Task<SAML2Metadata> GetAsync()
        {
            return SAML2Metadata.GetAsync(CmnClientParams.SpRp_Saml2MetadataUri, CmnClientParams.SpRp_Saml2EntityId);
        }

        /// <summary>メタデータを読む（キャッシュを使う）</summary>
        /// <param name="metadataUrl">string（相手のメタデータの URL）</param>
        /// <param name="expectedEntityId">string（期待する entityID。メタデータの entityID と違えば null を返す）</param>
        /// <returns>SAML2Metadata（引けなければ null）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static Task<SAML2Metadata> GetAsync(string metadataUrl, string expectedEntityId)
        {
            return SAML2Metadata.GetAsync(metadataUrl, expectedEntityId, null);
        }

        /// <summary>メタデータを読む（キャッシュを使う。取りに行く HttpClient を指定する版。#719）</summary>
        /// <param name="metadataUrl">string（相手のメタデータの URL）</param>
        /// <param name="expectedEntityId">string（期待する entityID。メタデータの entityID と違えば null を返す）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら共有の OAuth2AndOIDCClient.HttpClient）</param>
        /// <returns>SAML2Metadata（引けなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる。動作は GetAsync(metadataUrl, expectedEntityId) と同じで、取りに行く HttpClient だけを呼び出しごとに選べる。
        /// **キャッシュは URL ごとで、HttpClient が違っても共有する**（同じ URL・同じ entityID なら同じ中身なので）。
        /// そのため、ある HttpClient で取れたメタデータを、同じ URL を別の HttpClient で呼んだ呼び出しも、取りに行かずに引ける
        /// （メタデータは公開情報だが、「絞った HttpClient では、その URL の内容を読めない」とは言えない）。
        /// 引数の HttpClient が失敗しても、共有には倒さない（前に取れたものが在れば、それを使い続ける）。
        /// **2026/12/17 から、metadataUrl が https（かループバックの http）でなければ、取りに行かない**（取れなかったときと同じ扱い。
        /// SAML Metadata 4 は取得を TLS で守ることを SHOULD とし、この版はメタデータの署名を確かめないため（確かめるなら GetSignedAsync。#801）。
        /// 設定 OAuth2AndOidcRequireHttps が false なら取る。#811）。
        /// **2027/01/01 から、HttpClient がリダイレクトを辿った応答と、成功（2xx）でない応答も、取れなかったときと同じ扱い**（#888。メタデータの URL を移したときは、転送の後の URL を渡す）。
        /// </remarks>
        public static Task<SAML2Metadata> GetAsync(string metadataUrl, string expectedEntityId, HttpClient httpClient)
        {
            return SAML2Metadata.GetCoreAsync(metadataUrl, expectedEntityId, null, httpClient);
        }

        /// <summary>メタデータを読み、署名を確かめる（キャッシュを使う。#801）</summary>
        /// <param name="metadataUrl">string（相手のメタデータの URL）</param>
        /// <param name="expectedEntityId">string（期待する entityID。メタデータの entityID と違えば null を返す）</param>
        /// <param name="signingKey">RSA（メタデータの署名者の公開鍵。メタデータの外から受けた、信頼の根拠）</param>
        /// <returns>SAML2Metadata（引けない・署名が無い・署名が正しくなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **署名を確かめる**（SAML Metadata 2.0 4.3.3.2：Metadata consumers MUST validate signatures, when present）。
        /// 確かめ方は ParseSigned(xml, signingKey) の remarks。**署名の無いメタデータは null**（鍵を渡すのは、署名で守りたいときなので、署名を外した書き換えを通さない）。
        /// キャッシュは、URL と鍵（公開鍵の値）の組ごとで、署名を確かめない GetAsync のキャッシュとは分ける
        /// （確かめずに取ったもの・別の鍵で確かめたものを返さない）。
        /// 取り直しに失敗したとき・取得元が https でないとき（#811）の扱いは GetAsync(metadataUrl, expectedEntityId) と同じ。
        /// </remarks>
        public static Task<SAML2Metadata> GetSignedAsync(string metadataUrl, string expectedEntityId, RSA signingKey)
        {
            return SAML2Metadata.GetSignedAsync(metadataUrl, expectedEntityId, signingKey, null);
        }

        /// <summary>メタデータを読み、署名を確かめる（キャッシュを使う。取りに行く HttpClient を指定する版。#801）</summary>
        /// <param name="metadataUrl">string（相手のメタデータの URL）</param>
        /// <param name="expectedEntityId">string（期待する entityID。メタデータの entityID と違えば null を返す）</param>
        /// <param name="signingKey">RSA（メタデータの署名者の公開鍵。メタデータの外から受けた、信頼の根拠）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら共有の OAuth2AndOIDCClient.HttpClient）</param>
        /// <returns>SAML2Metadata（引けない・署名が無い・署名が正しくなければ null）</returns>
        /// <remarks>自由に利用できる。動作は GetSignedAsync(metadataUrl, expectedEntityId, signingKey) と同じ。</remarks>
        public static Task<SAML2Metadata> GetSignedAsync(string metadataUrl, string expectedEntityId, RSA signingKey, HttpClient httpClient)
        {
            if (signingKey == null)
            {
                return Task.FromResult<SAML2Metadata>(null);
            }

            return SAML2Metadata.GetCoreAsync(metadataUrl, expectedEntityId, signingKey, httpClient);
        }

        /// <summary>メタデータを読む（キャッシュを使う。signingKey が在れば署名を確かめる）</summary>
        /// <param name="metadataUrl">string</param>
        /// <param name="expectedEntityId">string</param>
        /// <param name="signingKey">RSA（null なら確かめない）</param>
        /// <param name="httpClient">HttpClient</param>
        /// <returns>SAML2Metadata（引けなければ null）</returns>
        private static async Task<SAML2Metadata> GetCoreAsync(
            string metadataUrl, string expectedEntityId, RSA signingKey, HttpClient httpClient)
        {
            if (string.IsNullOrEmpty(metadataUrl) || string.IsNullOrEmpty(expectedEntityId))
            {
                return null;
            }

            string cacheKey;

            try
            {
                cacheKey = SAML2Metadata.CacheKey(metadataUrl, signingKey);
            }
            catch (CryptographicException)
            {
                // 公開鍵を取り出せない鍵では、確かめられない
                return null;
            }

            SAML2Metadata cached = null;

            lock (SAML2Metadata._lock)
            {
                SAML2Metadata._cache.TryGetValue(cacheKey, out cached);
            }

            DateTime now = DateTime.UtcNow;

            if (cached != null
                && cached.EntityId == expectedEntityId
                && (now - cached.FetchedAt) <= SAML2Metadata._cacheLifetime
                && !cached.IsExpired(now))
            {
                return cached;
            }

            SAML2Metadata fetched = null;

            try
            {
                string xml = await OAuth2AndOIDCClient.GetStringAsync(new Uri(metadataUrl), httpClient).ConfigureAwait(false);
                fetched = (signingKey == null) ? SAML2Metadata.Parse(xml) : SAML2Metadata.ParseSigned(xml, signingKey);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("SAML2Metadata: " + ex.GetType().Name);
            }

            if (fetched == null)
            {
                // 取り直しに失敗した。前に取れたものが在れば、メタデータ自身の期限までは、それを使い続ける（SAML Metadata 2.0 4.3.1。#802）。
                Debug.WriteLine("SAML2Metadata: the metadata could not be read.");
                return (cached != null && cached.EntityId == expectedEntityId && !cached.IsExpired(DateTime.UtcNow)) ? cached : null;
            }

            if (fetched.EntityId != expectedEntityId)
            {
                Debug.WriteLine("SAML2Metadata: the entityID did not match the expected entityID.");
                return null;
            }

            lock (SAML2Metadata._lock)
            {
                SAML2Metadata._cache[cacheKey] = fetched;
            }

            return fetched;
        }

        /// <summary>メタデータの XML を解析する</summary>
        /// <param name="xml">string（EntityDescriptor）</param>
        /// <returns>SAML2Metadata（読めなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// IDPSSODescriptor の SingleSignOnService と KeyDescriptor を読む。
        /// DTD は処理しない（外から来た XML を読むため）。
        /// **根の EntityDescriptor と IDPSSODescriptor の validUntil・cacheDuration を読み**（ValidUntil・CacheDuration）、
        /// **validUntil が過ぎたもの・値が読めない（xs:dateTime・xs:duration の形でない、cacheDuration が負）ものは null**（SAML Metadata 2.0 2.3.2・4.3.1。#802）。
        /// 2026/12/17 までは、validUntil の過ぎたメタデータも読んでいた。
        /// </remarks>
        public static SAML2Metadata Parse(string xml)
        {
            if (string.IsNullOrEmpty(xml))
            {
                return null;
            }

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.PreserveWhitespace = false;
                doc.XmlResolver = null;

                using (XmlReader reader = XmlReader.Create(
                    new System.IO.StringReader(xml),
                    new XmlReaderSettings() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                {
                    doc.Load(reader);
                }

                XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace(SAML2Const.PrefixMetadata, SAML2Const.UrnMetadata);
                ns.AddNamespace(SAML2Const.PrefixDSig, SAML2Const.UrnDSig);

                XmlNode entity = doc.SelectSingleNode(SAML2Const.XPathEntityDescriptor, ns);

                if (entity == null)
                {
                    return null;
                }

                DateTime? validUntil = null;
                TimeSpan? cacheDuration = null;

                if (!SAML2Metadata.ReadCachePolicy(entity, ref validUntil, ref cacheDuration))
                {
                    return null;
                }

                foreach (XmlNode idpsso in doc.SelectNodes(SAML2Const.XPathIDPSSODescriptorInMetadata, ns))
                {
                    if (!SAML2Metadata.ReadCachePolicy(idpsso, ref validUntil, ref cacheDuration))
                    {
                        return null;
                    }
                }

                DateTime now = DateTime.UtcNow;

                if (validUntil.HasValue && validUntil.Value <= now)
                {
                    // 期限の過ぎたメタデータは使わない（SAML Metadata 2.0 2.3.2・4.3.1）
                    Debug.WriteLine("SAML2Metadata: the metadata has expired (validUntil).");
                    return null;
                }

                SAML2Metadata ret = new SAML2Metadata()
                {
                    EntityId = SAML2Metadata.Attr(entity, SAML2Const.AttrEntityID),
                    SsoRedirectLocation = SAML2Metadata.SsoLocation(doc, ns, SAML2Const.UrnBindingsRedirect),
                    SsoPostLocation = SAML2Metadata.SsoLocation(doc, ns, SAML2Const.UrnBindingsPost),
                    SigningCertificates = new List<string>(),
                    FetchedAt = now,
                    ValidUntil = validUntil,
                    CacheDuration = cacheDuration
                };

                XmlNodeList keys = doc.SelectNodes(SAML2Const.XPathKeyDescriptorInMetadata, ns);

                foreach (XmlNode key in keys)
                {
                    string use = SAML2Metadata.Attr(key, SAML2Const.AttrUse);

                    // 暗号化用の鍵は使わない。
                    if (use != "" && use != SAML2Const.KeyUseSigning)
                    {
                        continue;
                    }

                    XmlNode cer = key.SelectSingleNode(SAML2Const.XPathX509CertificateInKeyDescriptor, ns);

                    if (cer == null || string.IsNullOrEmpty(cer.InnerText))
                    {
                        continue;
                    }

                    // base64 の本体だけを採る（改行・空白は落とす）。
                    ret.SigningCertificates.Add(
                        cer.InnerText.Replace("\r", "").Replace("\n", "").Replace(" ", "").Replace("\t", "").Trim());
                }

                return string.IsNullOrEmpty(ret.EntityId) ? null : ret;
            }
            catch (Exception)
            {
                // 外から来た XML なので、例外にしない。
                return null;
            }
        }

        /// <summary>メタデータの XML の署名を確かめ、解析する（#801）</summary>
        /// <param name="xml">string（EntityDescriptor）</param>
        /// <param name="signingKey">RSA（メタデータの署名者の公開鍵。メタデータの外から受けた、信頼の根拠）</param>
        /// <returns>SAML2Metadata（読めない・署名が無い・署名が正しくなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **署名を確かめる**（SAML Metadata 2.0 4.3.3.2：Metadata consumers MUST validate signatures, when present, on the metadata document as described by [XMLSig]）。
        /// 求めるのは、次のすべて（どれかが欠ければ null）。
        /// - 根の EntityDescriptor が ID 属性を持ち、その ID を持つ要素が文書の中で 1 つだけ
        /// - 根の直下に XML 署名（Signature）が在り、その Reference が根の ID だけを指す（読む値は、すべて根の中なので、署名の範囲に入る）
        /// - 署名の方式は rsa-sha256・384・512（ダイジェストも、それに当たるもの。SAML2Bindings.VerifyPost の既定と同じ。#822）
        /// - signingKey の RSA が 2048 ビット以上（#828）
        /// - DTD を含まない（#770）
        /// - Reference の変換は、enveloped を含み、enveloped と Exclusive C14N（コメントの有無を問わない）だけ
        ///   （SAML Metadata 2.0 3.1.1 は enveloped の署名を求め、3.1.4 は、ほかの変換を断ってよいとする。断らないなら、署名から中身が外れていないことを確かめる必要がある）
        /// rsa-sha1 の署名は受けない（SAML Metadata 2.0 3.1.1 は rsa-sha1 への対応を SHOULD とするが、#822 で SAML の署名の既定から外した方針に揃える）。
        /// **署名の無いメタデータは null**（鍵を渡すのは、署名で守りたいときなので、署名を外した書き換えを通さない）。
        /// 空白は保ったまま確かめる（XML 署名の正規化は、空白のテキストも対象にする。SAML2Bindings.VerifyPost は保たない）。
        /// 確かめた後の値の読み方は Parse(xml) と同じ。
        /// validUntil の過ぎたメタデータは、署名が正しくても読まない（Parse と同じ。#802）。
        /// </remarks>
        public static SAML2Metadata ParseSigned(string xml, RSA signingKey)
        {
            if (string.IsNullOrEmpty(xml) || signingKey == null)
            {
                return null;
            }

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.PreserveWhitespace = true;
                doc.XmlResolver = null;

                using (XmlReader reader = XmlReader.Create(
                    new System.IO.StringReader(xml),
                    new XmlReaderSettings() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                {
                    doc.Load(reader);
                }

                XmlElement root = doc.DocumentElement;

                if (root == null
                    || root.LocalName != SAML2Metadata.EntityDescriptor
                    || root.NamespaceURI != SAML2Const.UrnMetadata)
                {
                    Debug.WriteLine("SAML2Metadata: the root is not an EntityDescriptor.");
                    return null;
                }

                string id = root.GetAttribute(SAML2Const.AttrID);

                if (string.IsNullOrEmpty(id))
                {
                    // ID が無ければ、署名の対象にできない（署名が無いのと同じ扱い）
                    Debug.WriteLine("SAML2Metadata: the EntityDescriptor has no ID.");
                    return null;
                }

                if (!SAML2Metadata.HasOnlyAllowedTransforms(root))
                {
                    // enveloped・Exclusive C14N 以外の変換は断る（署名から中身を外せないように。SAML Metadata 2.0 3.1.4）
                    Debug.WriteLine("SAML2Metadata: the signature of the metadata has a transform that is not allowed.");
                    return null;
                }

                SignedXml2 signedXml2 = new SignedXml2(signingKey);

                if (!signedXml2.Verify(xml, id, SAML2Metadata.SignatureMethods, true))
                {
                    Debug.WriteLine("SAML2Metadata: the signature of the metadata could not be verified.");
                    return null;
                }
            }
            catch (Exception)
            {
                // 外から来た XML なので、例外にしない。
                return null;
            }

            return SAML2Metadata.Parse(xml);
        }

        #endregion

        #region private

        /// <summary>根の要素の局所名（SAML Metadata 2.0 2.3.2）</summary>
        private const string EntityDescriptor = "EntityDescriptor";

        /// <summary>XML 署名の要素の局所名（XML Signature 4.1）</summary>
        private const string Signature = "Signature";

        /// <summary>受ける署名の方式（SAML2Bindings.VerifyPost の既定と同じ。#822）</summary>
        private static readonly string[] SignatureMethods = new string[]
        {
            SAML2Const.RSAwithSHA256, SAML2Const.RSAwithSHA384, SAML2Const.RSAwithSHA512
        };

        /// <summary>受ける変換（SAML Metadata 2.0 3.1.4。先頭は enveloped で、必須）</summary>
        private static readonly string[] AllowedTransforms = new string[]
        {
            "http://www.w3.org/2000/09/xmldsig#enveloped-signature",
            "http://www.w3.org/2001/10/xml-exc-c14n#",
            "http://www.w3.org/2001/10/xml-exc-c14n#WithComments"
        };

        /// <summary>根の直下の署名の Reference の変換が、受ける変換だけか（SAML Metadata 2.0 3.1.4）</summary>
        /// <param name="root">XmlElement（根の EntityDescriptor）</param>
        /// <returns>enveloped を含み、受ける変換だけなら true（署名が無い・変換が無いなら false）</returns>
        /// <remarks>署名・Reference の数と、Reference が根を指すことは、SignedXml2.Verify が確かめる。</remarks>
        private static bool HasOnlyAllowedTransforms(XmlElement root)
        {
            XmlElement signature = root[SAML2Metadata.Signature, SAML2Const.UrnDSig];

            if (signature == null)
            {
                return false;
            }

            XmlNamespaceManager ns = new XmlNamespaceManager(root.OwnerDocument.NameTable);
            ns.AddNamespace(SAML2Const.PrefixDSig, SAML2Const.UrnDSig);

            bool enveloped = false;

            foreach (XmlNode transform in signature.SelectNodes(
                SAML2Const.PrefixDSig + ":SignedInfo/" + SAML2Const.PrefixDSig + ":Reference/"
                + SAML2Const.PrefixDSig + ":Transforms/" + SAML2Const.PrefixDSig + ":Transform", ns))
            {
                string algorithm = SAML2Metadata.Attr(transform, "Algorithm");

                if (Array.IndexOf(SAML2Metadata.AllowedTransforms, algorithm) == -1)
                {
                    return false;
                }

                enveloped |= (algorithm == SAML2Metadata.AllowedTransforms[0]);
            }

            // enveloped の署名であること（SAML Metadata 2.0 3.1.1）。変換が無い Reference も断る
            return enveloped;
        }

        /// <summary>キャッシュの鍵（署名を確かめるなら、URL と公開鍵の値の組。確かめないなら URL）</summary>
        /// <param name="metadataUrl">string</param>
        /// <param name="signingKey">RSA（null なら確かめない）</param>
        /// <returns>キャッシュの鍵</returns>
        /// <remarks>公開鍵を取り出せない鍵は CryptographicException。</remarks>
        private static string CacheKey(string metadataUrl, RSA signingKey)
        {
            if (signingKey == null)
            {
                return metadataUrl;
            }

            RSAParameters p = signingKey.ExportParameters(false);
            return "signed\n" + Convert.ToBase64String(p.Modulus) + "." + Convert.ToBase64String(p.Exponent) + "\n" + metadataUrl;
        }

        /// <summary>SingleSignOnService の Location を読む</summary>
        /// <param name="doc">XmlDocument</param>
        /// <param name="ns">XmlNamespaceManager</param>
        /// <param name="binding">string</param>
        /// <returns>Location（無ければ空文字）</returns>
        private static string SsoLocation(XmlDocument doc, XmlNamespaceManager ns, string binding)
        {
            foreach (XmlNode node in doc.SelectNodes(SAML2Const.XPathSingleSignOnServiceInMetadata, ns))
            {
                if (SAML2Metadata.Attr(node, SAML2Const.AttrBinding) == binding)
                {
                    return SAML2Metadata.Attr(node, SAML2Const.AttrLocation);
                }
            }

            return "";
        }

        /// <summary>要素の validUntil・cacheDuration を読み、早い方・短い方に寄せる（SAML Metadata 2.0 2.3.2・2.4.1・4.3.1）</summary>
        /// <param name="node">XmlNode（EntityDescriptor・IDPSSODescriptor）</param>
        /// <param name="validUntil">DateTime?（UTC。これまでで最も早いもの）</param>
        /// <param name="cacheDuration">TimeSpan?（これまでで最も短いもの）</param>
        /// <returns>読めたら（属性が無いときも）true、値が読めなければ false</returns>
        /// <remarks>
        /// 4.3.1 は親の要素を優先するとするが、早い方・短い方を採れば、どちらの期限も超えない。
        /// cacheDuration の月は 28 日、年は 365 日として数える（暦の長さを超えないよう、短い側に倒す）。
        /// </remarks>
        private static bool ReadCachePolicy(XmlNode node, ref DateTime? validUntil, ref TimeSpan? cacheDuration)
        {
            XmlElement element = node as XmlElement;

            if (element == null)
            {
                return false;
            }

            try
            {
                if (element.HasAttribute(SAML2Const.AttrValidUntil))
                {
                    DateTime value = XmlConvert.ToDateTime(
                        element.GetAttribute(SAML2Const.AttrValidUntil), XmlDateTimeSerializationMode.RoundtripKind);

                    // 時差の無い値は UTC として読む
                    value = (value.Kind == DateTimeKind.Unspecified)
                        ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

                    if (!validUntil.HasValue || value < validUntil.Value)
                    {
                        validUntil = value;
                    }
                }

                if (element.HasAttribute(SAML2Const.AttrCacheDuration))
                {
                    string text = element.GetAttribute(SAML2Const.AttrCacheDuration);
                    TimeSpan value = XmlConvert.ToTimeSpan(text);

                    if (value < TimeSpan.Zero)
                    {
                        return false;
                    }

                    // XmlConvert.ToTimeSpan は 1 か月を 30 日に換算する。暦の 1 か月（最も短くて 28 日）を超えないよう、28 日に直す
                    // （1 年は 365 日で、暦の 1 年を超えない）
                    System.Text.RegularExpressions.Match ym = System.Text.RegularExpressions.Regex.Match(
                        text.Trim(), @"\AP(?:[0-9]+Y)?(?<m>[0-9]+)M", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

                    if (ym.Success)
                    {
                        value -= TimeSpan.FromDays(2 * long.Parse(ym.Groups["m"].Value, System.Globalization.CultureInfo.InvariantCulture));
                    }

                    if (!cacheDuration.HasValue || value < cacheDuration.Value)
                    {
                        cacheDuration = value;
                    }
                }

                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        /// <summary>属性値を読む（無ければ空文字）</summary>
        /// <param name="node">XmlNode</param>
        /// <param name="name">string</param>
        /// <returns>値</returns>
        private static string Attr(XmlNode node, string name)
        {
            if (node == null || node.Attributes == null)
            {
                return "";
            }

            XmlNode attr = node.Attributes[name];
            return (attr == null) ? "" : attr.Value;
        }

        /// <summary>証明書（base64 の DER）から RSA を作る</summary>
        /// <param name="base64">string</param>
        /// <returns>RSA（作れなければ null）</returns>
        /// <remarks>
        /// 証明書の読み込みはターゲットで分ける。
        /// new X509Certificate2(byte[]) は .NET 9 以降で旧形式（SYSLIB0057）、
        /// X509CertificateLoader は net48 に無い。
        /// </remarks>
        private static RSA ToRsa(string base64)
        {
            if (string.IsNullOrEmpty(base64))
            {
                return null;
            }

            try
            {
                byte[] der = Convert.FromBase64String(base64);
#if NETSTD
                X509Certificate2 x509 = X509CertificateLoader.LoadCertificate(der);
#else
                X509Certificate2 x509 = new X509Certificate2(der);
#endif
                return x509.GetRSAPublicKey();
            }
            catch (Exception)
            {
                Debug.WriteLine("SAML2Metadata: a signing certificate could not be read.");
                return null;
            }
        }

        #endregion
    }
}
