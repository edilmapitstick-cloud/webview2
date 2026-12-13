using System;
using System.IO;
using Microsoft.Web.WebView2.Core;
static class StartPage {
 public const string Url="https://start.webview2.invalid/";
 public static void Attach(CoreWebView2 core,CoreWebView2Environment env){
  core.AddWebResourceRequestedFilter(Url+"*",CoreWebView2WebResourceContext.All);
  core.WebResourceRequested+=(s,e)=>{
   if(!e.Request.Uri.StartsWith(Url,StringComparison.Ordinal))return;
   var data=typeof(StartPage).Assembly.GetManifestResourceStream("Homepage");
   e.Response=e.Request.Uri==Url?env.CreateWebResourceResponse(data,200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'none'; base-uri 'none'"):env.CreateWebResourceResponse(null,404,"Not Found","");
  };
 }
}
