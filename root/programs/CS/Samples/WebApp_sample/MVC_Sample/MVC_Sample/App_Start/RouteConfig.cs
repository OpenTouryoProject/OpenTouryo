//**********************************************************************************
//* テンプレート
//**********************************************************************************

// サンプル中のテンプレートなので、必要に応じて使用して下さい。

//**********************************************************************************
//* クラス名        ：RouteConfig
//* クラス日本語名  ：ルート定義に関する指定
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：－
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  20xx/xx/xx  ＸＸ ＸＸ         ＸＸＸＸ
//*  2026/12/03  玄人 幸道         外部ログインの戻りの口（ExternalLoginController）のルートを足した（URL は /Home/... のまま。#738）
//**********************************************************************************

using System.Web.Mvc;
using System.Web.Routing;

namespace MVC_Sample
{
    /// <summary>
    /// ルート定義に関する指定
    /// </summary>
    public class RouteConfig
    {
        /// <summary>
        /// ［ASP.NET MVC］ルート定義を追加するには？［3.5、4、C#、VB］ － ＠IT
        /// http://www.atmarkit.co.jp/fdotnet/dotnettips/1031aspmvcrouting1/aspmvcrouting1.html
        ///  RegisterRoutesメソッドはアプリケーション起動
        ///  （Startイベント・ハンドラ）のタイミングで呼び出されるメソッドで、
        ///  デフォルトのルート（名前はDefault）を追加している。
        /// </summary>
        public static void RegisterRoutes(RouteCollection routes)
        {
            routes.IgnoreRoute("{resource}.axd/{*pathInfo}");

            // ルートを追加するには、ルートの集合を表すRouteCollectionオブジェクトから
            // MapRouteメソッドを呼び出すだけだ。MapRouteメソッドの構文は、次のとおりである。

            // MapRouteメソッドの構文 
            // MapRoute(String name, String url [,Object defaults])  
            // ・ name：ルート名。
            // ・ url：URIパターン。
            // ・ defaults：初期値。 

            // **外部ログインの戻りの口**（#738）
            //   ExternalLoginController（画面の基底クラスを継がない）に置き、URL は /Home/... のまま当てる
            //   （設定の SpRp_RedirectUri・SpRp_Saml2AcsUri と、IdP の登録を変えない）。
            //   **既定のルートより前に置く**（既定のルートでは HomeController に当たり、見つからない）。
            routes.MapRoute(
                name: "ExternalLoginOidc",
                url: "Home/OAuth2AuthorizationCodeGrantClient",
                defaults: new { controller = "ExternalLogin", action = "OAuth2AuthorizationCodeGrantClient" }
            );

            routes.MapRoute(
                name: "ExternalLoginSaml2",
                url: "Home/Saml2AssertionConsumerService",
                defaults: new { controller = "ExternalLogin", action = "Saml2AssertionConsumerService" }
            );

            // Defaultルートを定義
            routes.MapRoute(
                name: "Default",
                url: "{controller}/{action}/{id}",
                defaults: new { controller = "Crud1", action = "Index", id = UrlParameter.Optional }
            );

            routes.MapRoute(
                name: "Default2",
                url: "{controller}/{action}/{id}",
                defaults: new { controller = "Crud2", action = "Index", id = UrlParameter.Optional }
            );
        }
    }
}
