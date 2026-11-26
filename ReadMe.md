# OBSharp

OBSharp 是一个面向 OBS Studio 的 .NET 插件宿主。它通过原生加载器启动 CoreCLR，并由托管运行时发现、加载和管理 .NET 插件。

## 项目组成

- `src/OBSharp.Loader`：NativeAOT 原生加载器，导出 OBS 模块入口并启动 .NET Runtime。
- `src/OBSharp.Runtime`：托管宿主，处理 OBS 生命周期、插件发现与加载。
- `src/OBSharp.Sdk`：插件开发 SDK，提供 `ObsPlugin` 基类及相关依赖。

## 插件开发

插件应引用 `OBSharp.Sdk`，并在插件程序集内提供一个非抽象的 `ObsPlugin` 子类。宿主通过依赖注入创建该类型，并依次调用插件生命周期方法。

```csharp
using OBSharp;

public sealed class ExamplePlugin(ObsPluginInfo info) : ObsPlugin(info)
{
    public override bool Load()
    {
        // 初始化插件；成功时返回 true。
        return true;
    }

    public override void Unload()
    {
        // 释放插件自行持有的资源。
    }
}
```

`ObsPlugin` 提供 `Name`、`Description`、`Load`、`PostLoad` 和 `Unload` 等成员。插件可重写 `PostLoad` 来执行依赖其他插件的初始化工作。

## 插件注册

宿主从 OBS 提供的数据目录读取 `plugins.ini`。每行使用以下格式指定插件程序集及是否启用：

```ini
<程序集路径> = <true|false>
```

路径可使用以下前缀：

- `$bin/`：OBS 模块二进制目录。
- `$binAny/`：托管程序集目录（通常为 `bin/any`）。
- `$data/`：OBS 模块数据目录。

## 构建

仓库通过 `global.json` 固定 .NET SDK 版本。恢复和构建 SDK：

```powershell
dotnet restore src/OBSharp.Sdk --graph --artifacts-path artifacts
dotnet build src/OBSharp.Sdk --graph --artifacts-path artifacts --configuration Release --no-restore
dotnet pack src/OBSharp.Sdk --graph --artifacts-path artifacts --configuration Release --no-restore --no-build
```

Runtime 和 Loader 需要针对目标 RID 构建；完整的多平台构建与打包由 [GitHub Actions workflow](.github/workflows/build.yml) 中的 `build-native` job 执行。

## 许可证

本项目使用 [GNU GPL v2](LICENSE) 许可证。
