# 【星布谷地插件】杏鲍菇助手

《星布谷地》的 Windows 桌面烹饪助手，支持按游戏画面识别制作页、浮层查配方、自由烹饪菜单和玩家菜谱编辑。

- [下载 Windows x64 运行包](https://github.com/majamika5-cyber/xingbaogu-assistant/releases/latest)
- [使用说明](使用说明.md)

解压运行包，并将 recipes.json 和杏鲍菇助手.exe 存放在同一个可写目录。v1.0 需要 Windows x64、.NET 9 Desktop Runtime（x64）及 Windows 简体中文 OCR。

## 编译

使用支持 .NET 9 的 Windows SDK 环境，从项目根目录运行：

~~~powershell
dotnet publish Cookbook.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o bin/publish
~~~

## 菜谱来源

当前收录 167 道菜。数据整理自社区提供的《星布谷地》公测版菜谱资料和米游社的[菜谱一图流](https://www.miyoushe.com/planet/article/79971999)。配方有差异时以游戏内图鉴为准。
