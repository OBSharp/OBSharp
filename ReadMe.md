# OBSharp

OBSharp 是面向 OBS Studio 的 .NET 插件宿主，包含插件加载器、插件运行时、插件 SDK 与插件管理器。

## 项目组成

- `src/OBSharp.Loader`：OBS 模块加载器。
- `src/OBSharp.Runtime`：插件运行时。
- `src/OBSharp.Sdk`：插件开发 SDK。
- `src/OBSharp.PluginManager`：插件管理器。

## 插件开发

插件引用 `OBSharp.Sdk`，并在程序集内提供一个非抽象的 `ObsPlugin` 子类。宿主创建该类型的实例，并依次调用 `Load`、`PostLoad`、`Unload`。

```csharp
using OBSharp;

public sealed class ExamplePlugin(ObsPluginInfo info) : ObsPlugin(info)
{
    public override bool Load() => true;

    public override void Unload()
    {
    }
}
```

`ObsPlugin` 提供 `Name`、`Description`、`Load`、`PostLoad`、`Unload`。插件可重写 `PostLoad`，执行依赖其他插件的初始化。

## 插件列表

插件列表是模块数据目录下的 `plugins.ini`，每行一个插件：

```ini
<插件名> = <true|false>
```

插件名为程序集文件名（不含 `.cil` 扩展名）。程序集路径由宿主按以下顺序解析：

1. Runtime 程序集所在目录：`<目录>/<插件>.cil`、`<目录>/<插件>/<插件>.cil`。
2. OBS 插件目录：
   - `<OBS_PLUGINS_PATH>/<插件>/<插件>.cil`，`OBS_PLUGINS_PATH` 为环境变量，多个路径按平台的路径分隔符分隔；
   - Windows：`%ProgramData%\obs-studio\plugins\<插件>\<插件>.cil`，或便携安装的 `plugins\<插件>\<插件>.cil`；
   - Linux：`/usr/<系统库>/obs-modules/plugins/<插件>.cil`、`$XDG_DATA_HOME/obs-studio/plugins/<插件>/<插件>.cil`；
   - macOS：`<插件>.plugin/Contents/MacOS/<插件>.cil`，位于 `OBS_PLUGINS_PATH` 或 `~/Library/Application Support/obs-studio/plugins`。

托管插件程序集使用 `.cil` 扩展名，不会被 OBS 作为非托管模块加载。未在 `plugins.ini` 中登记的插件默认禁用。

## 部署结构

```text
plugins/OBSharp/                  # Windows: %ProgramData%\obs-studio\plugins\OBSharp
                                  # Linux:   $XDG_DATA_HOME/obs-studio/plugins/OBSharp
  OBSharp.dll                     # OBS 模块，Linux 上为 OBSharp.so
  OBSharp.Runtime.dll             # 插件运行时
  ...                             # 运行时依赖
  data/                           # 模块数据目录
    plugins.ini
  OBSharp.PluginManager/
    OBSharp.PluginManager.cil     # 托管插件程序集
```

macOS 的插件包为 `OBSharp.plugin`：模块 `OBSharp.dylib` 与运行时位于 `Contents/MacOS/`，数据位于 `Contents/Resources/`。

## 插件管理器

`OBSharp.PluginManager` 在 OBS 的工具菜单中提供「OB# 插件管理器」菜单项，点击后打开独立窗口，列出宿主找到的插件，支持：

- 启用 / 禁用：立即加载或卸载，启用状态写回 `plugins.ini`；
- 重新加载：卸载后重新加载，加载失败的插件可用其重试；
- 刷新：重新扫描插件目录。

插件管理器自身默认禁用，首次使用前在 `plugins.ini` 中启用：

```ini
OBSharp.PluginManager = true
```

启用后，从 OBS 的「工具」菜单打开「OB# 插件管理器」窗口。

## 构建

仓库通过 `global.json` 固定 .NET SDK 版本。恢复、构建与打包 SDK：

```powershell
dotnet restore src/OBSharp.Sdk --graph --artifacts-path artifacts
dotnet build src/OBSharp.Sdk --graph --artifacts-path artifacts --configuration Release --no-restore
dotnet pack src/OBSharp.Sdk --graph --artifacts-path artifacts --configuration Release --no-restore --no-build
```

Runtime 与 Loader 按目标 RID 构建，多平台构建与打包由 [GitHub Actions workflow](.github/workflows/build.yml) 的 `build-native` job 执行。

## 许可证

本项目使用 [GNU GPL v2](LICENSE) 许可证。
