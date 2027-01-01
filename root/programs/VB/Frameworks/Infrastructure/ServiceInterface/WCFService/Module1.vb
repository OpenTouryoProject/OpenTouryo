'**********************************************************************************
'* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
'**********************************************************************************

#Region "Apache License"
'  
' Licensed under the Apache License, Version 2.0 (the "License");
' you may not use this file except in compliance with the License. 
' You may obtain a copy of the License at
'
' http://www.apache.org/licenses/LICENSE-2.0
'
' Unless required by applicable law or agreed to in writing, software
' distributed under the License is distributed on an "AS IS" BASIS,
' WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
' See the License for the specific language governing permissions and
' limitations under the License.
'
#End Region

'**********************************************************************************
'* クラス名        ：Program
'* クラス日本語名  ：WCFService（サービス インターフェイス基盤）
'*                   TCP/IPの.NETオブジェクトのバイナリ転送用メソッドを公開する。
'*
'* 作成者          ：生技 西野
'* 更新履歴        ：
'*
'*  日時        更新者            内容
'*  ----------  ----------------  -------------------------------------------------
'*  20xx/xx/xx  ＸＸ ＸＸ         新規作成
'**********************************************************************************

Imports System.Net.Http
Imports System.ServiceModel

Imports Touryo.Infrastructure.Business.Transmission
Imports Touryo.Infrastructure.Framework.Authentication

Namespace WCFService
    Module Module1

        Sub Main()
            'Console.ReadKey();
            ' 転送を辿らない（辿ると、要求の本文の資格情報を転送先へ送り直す。#889）
            OAuth2AndOIDCClient.HttpClient = New HttpClient(New HttpClientHandler With {.AllowAutoRedirect = False}) ' JwkSet取得用
            Using host As New ServiceHost(GetType(WCFTCPSvcForFx))
                host.Open()
                Console.ReadKey()
                host.Close()
            End Using
        End Sub

    End Module
End Namespace
