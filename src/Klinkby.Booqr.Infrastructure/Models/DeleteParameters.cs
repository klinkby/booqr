using System.Runtime.InteropServices;

namespace Klinkby.Booqr.Infrastructure.Models;

[StructLayout(LayoutKind.Auto)]
internal record struct DeleteParameters(int Id, DateTimeOffset Now);
