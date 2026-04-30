# Instagram 云控系统 - 项目交接文档

**创建时间**: 2026-03-11  
**更新时间**: 2026-04-20  
**当前版本**: v1.0 (开发中)  
**技术栈**: WPF + .NET 8 + MaterialDesign + 雷电模拟器 + EasyClick

---

## 📋 项目概述

构建 Instagram 云控系统，当前主要实现：
- 雷电模拟器批量管理 (WPF)
- 邮箱管理、验证码轮询与共享目录同步
- EasyClick / API2 协作链路

---

## 🎯 P0 优先级功能 (当前开发)

### 1. WPF 控制端 ✅ 框架已完成

**项目位置**: `src/InstagramCloudControl.WPF/`

**已完成:**
- [x] 项目框架搭建 (WPF + .NET 8)
- [x] MaterialDesign UI 集成
- [x] MVVM 架构 (CommunityToolkit.Mvvm)
- [x] 无边框窗口设计
- [x] 主界面 UI (标题栏/状态卡片/设备列表/日志面板)
- [x] LDPlayerManager 服务类 (模拟器管理核心)
- [x] SimulatorInfo 模型
- [x] AccountInfo 模型
- [x] MainWindowViewModel

**Token 与共享目录约定（运行期必须）**
- shared 目录：项目根目录下的 `shared/`（用于与模拟器侧共享）
- Token 文件：`shared/auth_token.json`（登录成功覆盖写入）
- 简化 Token：`shared/token.txt`（登录与定时刷新时覆盖写入，供模拟器侧直接读取）
- 交互目录：`shared/simulator_{index}/in`、`shared/simulator_{index}/out`（WPF ↔ 模拟器文件交互）
- Token 自动刷新/同步：应用运行期间定时执行（默认 30 分钟），优先用已保存账号重新登录获取新 token；失败则至少覆盖写入 token.txt

**LDPlayerManager 已实现功能:**
- 模拟器列表获取
- 创建/复制/删除模拟器
- 启动/关闭/批量启动/批量关闭
- 设备配置 (型号/分辨率/IMEI/MAC/DPI)
- APK 安装/卸载/启动/停止
- APK 安装（单台，自动等待 ADB/系统就绪 + 安装结果校验）
- APK 批量安装（每批 5 台，覆盖安装，自动启停，失败暂停防止卡死，安装结果校验）
- 文件推送/拉取/截图
- 外部脚本执行对接 (带参数)

**待完成:**
- [ ] 界面按钮事件绑定完善
- [ ] 设备卡片点击交互
- [ ] 账号管理界面
- [ ] 任务执行界面
- [ ] 数据监控图表

---

### 2. Instagram 注册流程 📱 P1 优先级（待重新定义）

**流程:**
```
WPF 选择设备 → 分配邮箱任务 → 外部流程执行 → 等待验证码 → 回填验证码 → 完成注册 → 回馈结果
```

**注册参数:**
- 邮箱：当前以本地 SQLite 邮箱池分配为主
- 用户名：自动生成 (user_随机数)
- 密码：自动生成 (12 位随机)
- 生日：随机生成 (18-35 岁)
- 验证码：当前以 Outlook/Graph 轮询回填为主

**说明:**
- 当前仓库内的旧批量注册占位入口已清理
- 若后续恢复注册编排，应以新的独立规格重新定义并接线

---

## 📁 项目结构

```
ins/
├── PROJECT_HANDOFF.md          # 项目交接文档 (本文件)
├── README.md                   # 项目说明
├── src/
│   ├── InstagramCloudControl/          # 旧 C# 项目 (WinForms)
│   ├── InstagramCloudControl.WPF/      # 新 WPF 项目 (当前开发)
│   │   ├── Models/
│   │   │   ├── SimulatorInfo.cs
│   │   │   └── AccountInfo.cs
│   │   ├── ViewModels/
│   │   │   └── MainWindowViewModel.cs
│   │   ├── Services/
│   │   │   └── LDPlayerManager.cs
│   │   ├── Views/
│   │   ├── Utils/
│   │   ├── App.xaml
│   │   ├── MainWindow.xaml
│   │   └── InstagramCloudControl.WPF.csproj
└── ...
```

---

## 🔧 开发环境

### WPF 项目
```bash
cd src/InstagramCloudControl.WPF
dotnet build
dotnet run
```

### NuGet 包
- MaterialDesignThemes 5.3.0
- CommunityToolkit.Mvvm 8.4.0

### 雷电模拟器
- 默认路径：`C:\leidian\LDPlayer9`
- 控制台命令：`dnconsole.exe` 或 `ldconsole.exe`
- ADB 端口：5555 + index * 2

---

## 📝 下一步开发任务

### 立即可做
1. **测试 WPF 界面** - 选择雷电路径，测试添加/启动/关闭模拟器
2. **完善 ViewModel** - 添加更多命令和属性
3. **账号管理** - 实现账号 CRUD 和绑定功能

### 后续联调方向
1. 统一当前邮箱主链路与统计口径
2. 明确注册编排是否继续保留
3. 若保留，则按新规格重新接通端到端流程

---

## 📊 需求文档

完整需求规格说明书：
- 飞书文档：https://feishu.cn/docx/G8I6dlFyOoG2NWxKpR9ch9O8nmh

---

## 💡 开发建议

### WPF 开发
- 使用 MVVM 模式，所有逻辑在 ViewModel
- 使用 MaterialDesign 组件库
- 数据绑定使用 `{Binding}` 语法
- 命令使用 `[RelayCommand]` 特性

---

## ⚠️ 注意事项

1. 雷电模拟器路径需要用户手动选择
2. 邮箱验证码链路当前依赖本地 SQLite + Outlook/Graph 轮询能力
3. Instagram 注册有风控限制 (单设备 5 个/天)
4. 需要代理 IP 池防关联

---

_文档由 牛马 🐴 创建 | 最后更新：2026-03-11_
