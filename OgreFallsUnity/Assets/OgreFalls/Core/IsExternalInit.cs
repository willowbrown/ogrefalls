// Unity's C# 9 compiler needs this type for records and init-only properties; .NET Standard 2.1 doesn't have it.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
