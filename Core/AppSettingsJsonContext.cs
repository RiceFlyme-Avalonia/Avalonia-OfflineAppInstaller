using System.Text.Json.Serialization;

namespace OfflineAppInstaller.Core;

/// <summary>
/// 配置 DTO 的 System.Text.Json 源生成器上下文。
/// 单文件裁剪发布时运行时反射元数据可能被裁剪/禁用（抛 "Reflection-based serialization
/// has been disabled"）；源生成器在编译期生成强类型元数据，不依赖反射。
/// </summary>
[JsonSerializable(typeof(OfflineConfig))]
[JsonSerializable(typeof(List<OfflineEntry>))]
[JsonSerializable(typeof(OfflineEntry))]
public partial class AppSettingsJsonContext : JsonSerializerContext
{
}
