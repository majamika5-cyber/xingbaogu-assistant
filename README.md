# 【星布谷地插件】杏鲍菇助手 v1.4

《星布谷地》的 Windows 桌面助手。通过屏幕画面识别烹饪、友邻对话和星订单，点击游戏画面上的问号查看提示。无需放进游戏安装目录。

[下载 Windows x64 运行包](https://github.com/majamika5-cyber/xingbaogu-assistant/releases/latest) · [反馈问题](https://github.com/majamika5-cyber/xingbaogu-assistant/issues)

## 开始使用

1. 准备 Windows x64、[.NET 9 桌面运行时（x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/9.0) 和 Windows 简体中文 OCR。
2. 将运行包完整解压到可写目录。完整版用户请打开「运行版」文件夹。保持 `杏鲍菇助手.exe` 和 `recipes.json` 在同一目录。
3. 启动游戏和助手，在「识别助手」选中游戏窗口，点击「开始识别」。助手会最小化到任务栏。
4. 切回游戏，在目标页面点击问号。建议使用窗口化或无边框全屏。独占全屏下可能看不到浮层。

## 功能

- **烹饪**　制作页查配方，自由烹饪页浏览菜单。可在「菜谱查询」编辑、新增或还原配方，在「设置」手动更新菜谱库。
- **友邻**　对话时在问号上方查看送礼偏好。如果识别错人，点击「切换友邻」。助手内可按名字、类型或礼物搜索，当前有 10 位友邻的偏好资料。
- **星订单**　菜名揭露并匹配成功后，点击对应问号查看配方。滚动后请稍等画面稳定。遇到近似匹配，请核对菜名。

## 升级和排查

升级前从系统托盘彻底退出旧版，将运行包解压到原助手目录。保留 `player-recipes.json` 和 `settings.json` 即可沿用个人菜谱与设置。

遇到问题可在「设置 → 故障诊断」选择症状并导出日志。请注明发生时间、操作步骤和预期结果。发布到 GitHub 前请检查内容，公开反馈对所有人可见。

## 从源码编译

在 Windows 安装 .NET 9 SDK，进入包含 `Cookbook.csproj` 的源码目录后执行以下命令。

~~~powershell
dotnet publish Cookbook.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o bin/publish
~~~

## 资料参考

[米游社菜谱一图流](https://www.miyoushe.com/planet/article/79971999) · [友邻资料](https://xbgd.pid.im/neighbors/) · [星订单指南](https://gamewith.ai/petitplanet/zh-hans/articles/stardash-guide)

社区资料可能随游戏版本变化，请以游戏实际显示为准。
