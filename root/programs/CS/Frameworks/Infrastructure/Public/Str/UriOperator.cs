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
//* クラス名        ：UriOperator
//* クラス日本語名  ：URL の比較・判定
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の E-2）
//*  2026/10/22  玄人 幸道         StringExtractor.GetParameterFromQueryString を移した（StringExtractor 側は転送して Obsolete）
//*  2026/10/22  玄人 幸道         DPoP の htu の比較（IsSameWithoutQuery）を DPoPProof へ移した（DPoP 専用で、汎用の部品ではないため）。
//*                                WithoutQuery は GetUrlWithoutQueryAndFragment に改名し、末尾の "/" を落とすのをやめた（htu の比較の側で行う）
//*  2026/10/22  玄人 幸道         GetUrlWithoutQueryAndFragment を http / https に限った（Linux でパスが file:// の絶対 URI として読め、OS で結果が変わったため）
//*  2026/12/02  玄人 幸道         OS・TFM によらず、書かれたとおりの絶対 URI を読む TryCreateAbsoluteUri を追加し、
//*                                IsHttpsOrLoopback・GetUrlWithoutQueryAndFragment をそれに寄せた（#728。汎用認証サイトの MultiPurposeAuthSite#437 と同じ読み方）
//*  2026/12/11  玄人 幸道         GetParameterFromQueryString を、部分文字列の照合から「?・&・#」で区切った「名前=値」の名前の一致にした
//*                                （後方の一致する別の名前に当たる、値が空だと続く文字列を返す、素片が付く、を直した）
//**********************************************************************************

using System;
using System.Linq;

namespace Touryo.Infrastructure.Public.Str
{
    /// <summary>URL の操作（判定・抽出）</summary>
    public class UriOperator
    {
        #region 判定

        /// <summary>OS・TFM によらず、書かれたとおりの絶対 URI として読む（#728）</summary>
        /// <param name="value">URI の文字列</param>
        /// <param name="uri">読めた URI（読めなければ null）</param>
        /// <param name="schemes">受けるスキーム（大文字小文字を区別しない）。渡さなければ、file 以外のすべて</param>
        /// <returns>読めて、受けるスキームなら true</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **Uri.TryCreate(value, UriKind.Absolute, out uri) は、OS と TFM で結果が変わる**ので、それだけで絶対 URI かを決めない。
        /// - Unix では、"/" で始まる値（RFC 3986 4.2 の absolute-path reference。相対参照）を、file:// の絶対 URI として受ける（Windows では受けない）
        /// - "//host"（network-path reference）・"C:/x" は、Windows でも file として受ける
        /// - IsWellFormedUriString は、符号化していない非 ASCII を、net48 では断り、net10.0 では受ける
        ///
        /// そのため、次をすべて満たすものだけを受ける（汎用認証サイトの MultiPurposeAuthSite#437 と同じ読み方）。
        /// 1. ASCII の印字できる文字（"!"〜"~"）だけ（RFC 3986 2：URI は ASCII の限られた文字。空白・非 ASCII は符号化する）
        /// 2. Uri.IsWellFormedUriString(value, UriKind.Absolute)
        /// 3. Uri.TryCreate(value, UriKind.Absolute, out uri)
        /// 4. スキームが file でない（上の OS の違いは、すべて file として現れる）。schemes を渡せば、そのどれか
        /// </remarks>
        public static bool TryCreateAbsoluteUri(string value, out Uri uri, params string[] schemes)
        {
            uri = null;

            if (string.IsNullOrEmpty(value) || value.Any(c => c < '!' || '~' < c))
            {
                return false;
            }

            if (!Uri.IsWellFormedUriString(value, UriKind.Absolute)
                || !Uri.TryCreate(value, UriKind.Absolute, out Uri parsed)
                || parsed.Scheme == Uri.UriSchemeFile)
            {
                return false;
            }

            if (schemes != null && 0 < schemes.Length
                && !schemes.Any(s => string.Equals(s, parsed.Scheme, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            uri = parsed;
            return true;
        }

        /// <summary>https か、ループバックの http か</summary>
        /// <param name="url">URL</param>
        /// <returns>どちらかなら true</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 検証鍵（jwks_uri）やメタデータの取得先として使ってよい URL かの判定に使う。
        /// 平文の http では中身を差し替えられるので、https を要求する。
        /// 開発と試験のために、ループバック（localhost / 127.0.0.0/8 / [::1]）だけは http を許す
        /// （RFC 8252 7.3 が折り返し先で同じ扱いをしている）。
        /// URL は TryCreateAbsoluteUri で読む（#728）。2026/12/02 から、符号化していない空白・非 ASCII を含む URL、
        /// IsWellFormedUriString が断る URL（"|"・"{" など、符号化していない文字を含むもの）は false。
        /// </remarks>
        public static bool IsHttpsOrLoopback(string url)
        {
            if (!UriOperator.TryCreateAbsoluteUri(url, out Uri uri, Uri.UriSchemeHttps, Uri.UriSchemeHttp))
            {
                return false;
            }

            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return true;
            }

            return uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        }

        #endregion

        #region 抽出

        /// <summary>クエリ（?）と素片（#）を除いた URL を返す</summary>
        /// <param name="url">URL</param>
        /// <returns>クエリと素片を除いた URL（http / https の絶対 URL でなければ空文字）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// スキーム・ホスト・ポート・パスを残す（Uri.GetLeftPart(UriPartial.Path)）。
        /// 既定のポートは省かれ、スキームとホストは小文字になる（Uri の正規化に従う）。
        /// 末尾の "/" は落とさない。
        /// http / https だけを扱う。Linux では "/p" のようなパスも絶対 URI（file:///p）として読めてしまい、
        /// OS で結果が変わるため。
        /// **クエリと素片を先に切り落とし、残り（スキーム・ホスト・ポート・パス）を TryCreateAbsoluteUri で読む**（#728）。
        /// 2026/12/02 から、その部分に符号化していない空白・非 ASCII・IsWellFormedUriString が断る文字（"|"・"{" など）があれば空文字。
        /// 捨てるクエリ・素片の中の文字では断らない（結果に関わらないため。DPoP の htu は要求の URL から作られ、クエリを含みうる）。
        /// </remarks>
        public static string GetUrlWithoutQueryAndFragment(string url)
        {
            if (!UriOperator.TryCreateAbsoluteUri(
                UriOperator.CutQueryAndFragment(url), out Uri uri, Uri.UriSchemeHttp, Uri.UriSchemeHttps))
            {
                return "";
            }

            return uri.GetLeftPart(UriPartial.Path);
        }

        /// <summary>最初の "?" か "#" から後ろを切り落とす（#728）</summary>
        /// <param name="url">URL</param>
        /// <returns>切り落とした文字列（null は null）</returns>
        /// <remarks>RFC 3986 3：クエリは最初の "?"、素片は最初の "#" から始まる（パスとオーソリティはどちらも含まない）。</remarks>
        private static string CutQueryAndFragment(string url)
        {
            if (url == null)
            {
                return null;
            }

            int i = url.IndexOfAny(new char[] { '?', '#' });
            return (i < 0) ? url : url.Substring(0, i);
        }

        /// <summary>QueryStringから指定のパラメタ値を抽出する</summary>
        /// <param name="paramName">string</param>
        /// <param name="rawUrl">string</param>
        /// <returns>指定のパラメタ値</returns>
        /// <remarks>
        /// 自由に利用できる（StringExtractor から移した）。
        /// 値は URL デコードしない。「値が空」と「名前が無い」は区別できない（どちらも空文字）。
        ///
        /// **「?」「&amp;」「#」で区切った「名前=値」のうち、名前が paramName と一致する（大文字・小文字を区別する）最初のものの値を返す。**
        /// rawUrl は、URL でも、クエリ文字列だけ（a=1&amp;b=2）でもよい。素片（#）の中の「名前=値」も見る（インプリシットの応答など）。
        /// paramName が空、rawUrl が null なら空文字。
        ///
        /// **2026/12/11 より前**は、rawUrl の中を「paramName=」の部分文字列で探していた（正規表現）ので、次の誤りがあった。
        /// - 名前の後方が一致する別のパラメタに当たった（xstate=1&amp;state=2 の state が 1）
        /// - 値が空だと、続く文字列を返した（state=&amp;a=b の state が &amp;a=b）
        /// - 末尾の値に、素片（#…）が付いたまま返った
        /// - paramName を正規表現に埋め込んでおり、記号を含む名前で例外になりえた。rawUrl が null なら NullReferenceException
        /// </remarks>
        public static string GetParameterFromQueryString(string paramName, string rawUrl)
        {
            if (string.IsNullOrEmpty(paramName) || string.IsNullOrEmpty(rawUrl))
            {
                return "";
            }

            // 「?」「&」「#」で区切り、「名前=値」の名前が一致する最初のものを返す（名前は = の前まで）
            foreach (string pair in rawUrl.Split('?', '&', '#'))
            {
                int eq = pair.IndexOf('=');
                if (eq < 0) continue;

                if (string.Equals(pair.Substring(0, eq), paramName, StringComparison.Ordinal))
                {
                    return pair.Substring(eq + 1);
                }
            }

            return "";
        }

        #endregion
    }
}
