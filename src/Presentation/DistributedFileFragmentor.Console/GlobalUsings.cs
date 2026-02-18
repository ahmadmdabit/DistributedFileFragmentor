global using System;
global using System.Collections.Generic;
global using System.Linq;
global using System.Text;
global using System.Threading.Tasks;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DistributedFileFragmentor.Console.Tests")]
// Required for NSubstitute to create dynamic proxies of internal interfaces
// DynamicProxyGenAssembly2 is Castle.DynamicProxy's runtime-generated assembly
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DynamicProxyGenAssembly2")]
