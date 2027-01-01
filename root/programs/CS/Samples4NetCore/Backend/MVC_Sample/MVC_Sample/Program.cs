//**********************************************************************************
//* テンプレート
//**********************************************************************************

// サンプル中のテンプレートなので、必要に応じて使用して下さい。

//**********************************************************************************
//* クラス名        ：Program
//* クラス日本語名  ：Program
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：－
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  20xx/xx/xx  ＸＸ ＸＸ         ＸＸＸＸ
//**********************************************************************************

using System.Net.Http;

using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Hosting;

using Touryo.Infrastructure.Framework.Authentication;

namespace MVC_Sample
{
    /// <summary>Program</summary>
    public class Program
    {
        /// <summary>
        /// Main（エントリポイント）</summary>
        /// <param name="args">コマンドライン引数</param>
        public static void Main(string[] args)
        {
            // OpenID用
            // 転送を辿らない（辿ると、要求の本文の資格情報を転送先へ送り直す。#889）
            OAuth2AndOIDCClient.HttpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

            // BuildWebHostが返すIWebHostをRunする。
            // 呼び出し元スレッドは終了までブロックされる。
            Program.BuildWebHost(args).Run();
        }

        /// <summary>BuildWebHost</summary>
        /// <param name="args">コマンドライン引数</param>
        /// <returns>IHost</returns>
        public static IHost BuildWebHost(string[] args)
        {
            // WebHost経由で、IWebHost, IWebHostBuilderにアクセスする。
            // Host経由で、IHost, IHostBuilderにアクセスする。

            //return WebHost.CreateDefaultBuilder(args) //  IWebHostBuilderを取得する。
            //    .UseStartup<Startup>() // IWebHostBuilder.UseStartup<TStartup> メソッドにStartupクラスを指定。
            //    .Build(); // IWebHostBuilder.Build メソッドでIWebHostクラスインスタンスを返す。

            return Host.CreateDefaultBuilder(args) // IHostBuilderを取得する。
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>(); // Startupクラスを指定
                })
                .Build(); // IHostを返す
        }
    }
}
