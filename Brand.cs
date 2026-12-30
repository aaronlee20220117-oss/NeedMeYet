using System;
using System.Drawing;
using System.IO;
using System.Reflection;

[assembly:AssemblyTitle("NeedMeYet?")]
[assembly:AssemblyProduct("NeedMeYet?")]
[assembly:AssemblyDescription("NeedMeYet?")]
[assembly:AssemblyFileVersion("0.38.8.0")]
[assembly:AssemblyInformationalVersion("0.38.8")]
[assembly:AssemblyVersion("0.38.8.0")]

namespace AgentGlance {
 static class Brand {
  internal const string Name="NeedMeYet?";
  internal static Icon AtSize(int pixels){
   using(Stream stream=typeof(Brand).Assembly.GetManifestResourceStream("NeedMeYet.ico")){
    if(stream==null)throw new InvalidOperationException("Missing application icon.");
    return new Icon(stream,pixels,pixels);
   }
  }
 }
}
