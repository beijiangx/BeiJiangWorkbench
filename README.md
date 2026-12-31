# 北酱工作台 · BeiJiangWorkbench

适用于 Unity 2022.3 的 VRChat Avatar 编辑工具。

## VCC 安装

先安装 VRChat Avatars SDK 和 [Modular Avatar](https://modular-avatar.nadena.dev/)。在 VCC 的 Settings → Packages → Add Repository 中添加

```text
https://raw.githubusercontent.com/beijiangx/BeiJiangWorkbench/main/index.json
```

在项目 Manage Project 中安装北酱工作台。后续版本在同一处选择更新。Unity 入口为「北酱工具」。

## 旧版迁移

先备份工程。请勿让 Assets/BeiJiangTools 与 VCC 版共存。旧 ZIP 没有固定 GUID，若场景或 Prefab 已挂载 BJNestedMenuLock，请先记录密码锁参数和物品列表，移除旧组件，关闭 Unity，把旧工具目录和对应 .meta 移出工程。安装 VCC 版后重新挂载、核对 Installer 和列表。建议先在副本测试。以后升级保留包内 .meta。

## 发布新版本

将源码和对应 .meta 提交到 Package，最后递增 Package/package.json 的 version，例如 1.21.1。推送到 main 后查看 Actions → Publish VCC package。工作流需要写入权限。也可以在本地使用 Python 3.10+ 运行 python build.py 后提交 Package、dist 和 index.json。请保留旧版本 ZIP，不要覆盖同版本。发布前请在 Unity 中验证构建。
