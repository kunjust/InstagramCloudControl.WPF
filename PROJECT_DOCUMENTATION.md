# Instagram 云控系统 - 项目文档

> 最后更新：2026 年 4 月  
> 项目状态：开发中 (模拟器管理 100% 完成)

---

## 📋 目录

1. [项目概述](#项目概述)
2. [已完成功能](#已完成功能)
3. [核心文件清单](#核心文件清单)
4. [技术栈](#技术栈)
5. [快速开始](#快速开始)
6. [外部依赖](#外部依赖)

---

## 项目概述

**项目名称**：Instagram 云控系统 - LDPlayer 模拟器管理

**功能目标**：
- ✅ 批量管理 LDPlayer 模拟器
- ✅ 邮箱管理与验证码轮询
- ✅ Instagram 用户 ID 管理
- ✅ API2 / EasyClick 协作
- ⏸️ 注册编排待重新定义

**系统定位**：
- **专注**：LDPlayer 模拟器管理
- **独立**：EasyClick 脚本由用户自行开发和维护
- **开放**：提供完善的 ADB 命令封装，方便与 EasyClick 集成

**架构设计**：
```
┌─────────────┐      ┌──────────────────────┐
│  WPF 客户端   │ ──→  │ 本地 HTTP / shared 桥接 │
└─────────────┘      └──────────────────────┘
       │                        │
       │                        ├── EasyClick / API2 脚本
       │                        └── shared 目录
       │
       ├── LDPlayer / ADB
       └── SQLite + Outlook/Graph 轮询
```

---

## ✅ 已完成功能

### 1. 模拟器管理 (100%)

**文件**：`Services/LDPlayerManager.cs`

**功能**：
- ✅ 检测 LDPlayer 环境
- ✅ 获取模拟器列表
- ✅ 添加/删除模拟器
- ✅ 启动/关闭模拟器（单个/批量）
- ✅ 复制模拟器（支持批量复制、名称递增）
- ✅ APK 安装/卸载（批量安装、失败暂停）
- ✅ 设备配置（分辨率、DPI 等）
- ✅ ADB 命令封装（自动连接/自愈）
- ✅ 共享目录服务

**测试状态**：✅ 已测试

---

### 2. 邮箱管理与验证码链路 (100%)

**文件**：
- `Services/EmailManagementDbService.cs` - 邮箱主库与分配服务
- `Services/OutlookCodePollingService.cs` - 验证码轮询服务
- `Services/GraphTokenRefreshService.cs` - 邮箱令牌刷新

**功能**：
- ✅ 本地 SQLite 邮箱池管理
- ✅ 邮箱列表展示、启停、分页、排序
- ✅ 用户隔离取号
- ✅ Outlook/Graph 验证码轮询
- ✅ 对标池与相关状态流转
- ✅ MySQL 备份同步

**测试状态**：✅ 已测试

---

### 3. 对标 / Instagram 用户 ID 管理 (100%)

**功能**：
- ✅ 本地 SQLite 表 `instagram_user_ids`
- ✅ 文本框批量录入（支持换行）
- ✅ 自动去重
- ✅ 导入/导出

**入口**：主界面「账号状态」卡片内 `对标`

**测试状态**：✅ 已测试

---

### 4. 数据库 (100%)

**文件**：`Services/DatabaseService.cs`

**数据库类型**：SQLite

**数据表**：
```sql
-- 邮箱账号表
CREATE TABLE email_accounts (
    id INTEGER PRIMARY KEY,
    email TEXT UNIQUE,
    password TEXT,
    domain TEXT,
    status TEXT DEFAULT 'active',
    created_at DATETIME,
    used_count INTEGER DEFAULT 0
);

-- Instagram 账号表
CREATE TABLE instagram_accounts (
    id INTEGER PRIMARY KEY,
    email TEXT,
    username TEXT UNIQUE,
    password TEXT,
    birthday TEXT,
    device_name TEXT,
    status TEXT DEFAULT 'pending',
    created_at DATETIME
);

-- Instagram 用户 ID 表
CREATE TABLE instagram_user_ids (
    id INTEGER PRIMARY KEY,
    username TEXT UNIQUE,
    created_at DATETIME
);
```

**测试状态**：✅ 已测试

---

### 5. UI 界面 (100%)

**文件**：`MainWindow.xaml`, `MainWindow.xaml.cs`

**已完成**：
- ✅ 主窗口布局（暖色调设计）
- ✅ 模拟器列表（7 列网格）
- ✅ 设备卡片（在线/离线颜色区分）
- ✅ 批量操作按钮（启动/停止/删除）
- ✅ 批量安装 APK 按钮
- ✅ 复制设备按钮
- ✅ 日志面板（可复制，自动滚动）
- ✅ 邮箱管理入口
- ✅ 用户 ID 管理入口

**测试状态**：✅ 可运行

---

### 6. 用户名生成器 (100%)

**文件**：`Services/UsernameGenerator.cs`

**功能**：
- ✅ 真人风格用户名（50 名字×50 姓氏）
- ✅ 随机密码生成（12 位）
- ✅ 随机生日生成（18-35 岁）

**示例输出**：
```
sarah.smith.2024
mike_johnson_99
emma.williams
```

**测试状态**：✅ 已测试

---

## 📁 核心文件清单

### WPF 项目

```
src/InstagramCloudControl.WPF/
├── App.xaml(.cs)                    # 应用入口 ✅
├── MainWindow.xaml(.cs)             # 主窗口 ✅
├── Views/EmailManagementView.xaml   # 邮箱管理窗口 ✅
├── InstagramUserIdWindow.cs         # 用户 ID 管理窗口 ✅
├── Services/
│   ├── DatabaseService.cs           # SQLite 数据库 ✅
│   ├── EmailManagementDbService.cs  # 邮箱主链路服务 ✅
│   ├── OutlookCodePollingService.cs # 验证码轮询 ✅
│   ├── GraphTokenRefreshService.cs  # 邮箱 token 刷新 ✅
│   ├── LDPlayerManager.cs           # 模拟器管理 ✅
│   ├── SharedDirectoryService.cs    # 共享目录服务 ✅
│   └── UsernameGenerator.cs         # 用户名生成器 ✅
├── ViewModels/
│   ├── MainWindowViewModel.cs       # 主窗口 ViewModel ✅
│   ├── EmailManagementViewModel.cs  # 邮箱管理 ViewModel ✅
│   └── Api2ManagementViewModel.cs   # API2 管理 ViewModel ✅
└── Models/
    ├── EmailAccount.cs              # 邮箱模型 ✅
    ├── SimulatorInfo.cs             # 模拟器模型 ✅
    └── AccountInfo.cs               # 账号模型 ✅
```

### 项目级文档

```
PROJECT_DOCUMENTATION.md             # 本文档 ✅
PROJECT_HANDOFF.md                   # 交接文档 ✅
API_DOCS.md                          # 控制端 HTTP 接口说明 ✅
API2_DOCS.md                         # API2 协议说明 ✅
swagger.json                         # Swagger 定义 ✅
```

---

## 🛠️ 技术栈

| 模块 | 技术 | 版本 |
|------|------|------|
| WPF 客户端 | .NET 8 + WPF | 8.0 |
| MVVM 框架 | CommunityToolkit.Mvvm | 8.4.0 |
| UI 组件库 | MaterialDesignThemes | 5.3.0 |
| 数据库 | SQLite | 3.0 |
| 模拟器 | LDPlayer9 | 最新 |
| 邮箱验证码 | SQLite + Outlook/Graph | 当前主链路 |

---

## 🚀 快速开始

### 环境要求

- Windows 10/11
- .NET 8.0 Runtime
- LDPlayer9 模拟器

### 安装步骤

1. **安装 LDPlayer9**
   ```
   默认路径：C:\leidian\LDPlayer9
   ```

2. **编译项目**
   ```bash
   cd src/InstagramCloudControl.WPF
   dotnet build
   ```

3. **运行程序**
   ```bash
   dotnet run
   ```

4. **配置 LDPlayer 路径**
   - 启动程序后，在顶部配置栏输入 LDPlayer 路径
   - 或点击「📁 浏览」选择路径
   - 点击「✅ 检测」验证

### 功能使用

#### 1. 模拟器管理

- **添加设备**：点击「➕ 添加设备」，输入数量
- **复制设备**：点击「📄 复制设备」，选择源设备和数量
- **批量启动**：点击「▶️ 全部启动」
- **批量停止**：点击「⏹️ 全部停止」
- **安装 APK**：点击设备卡片上的「📦」按钮

#### 2. 邮箱管理

- 点击主窗口「📧 邮箱管理」按钮
- 导入和维护邮箱池
- 查看邮箱状态与验证码
- 处理对标池与取号行为

#### 3. 对标 / 用户 ID 管理

- 点击主窗口「对标」按钮
- 批量录入用户名（一行一个）
- 自动去重保存

---

## 🌐 外部依赖

### 邮箱与验证码链路

**当前主链路**：
- 本地 SQLite 作为邮箱与验证码主库
- Outlook/Graph 轮询作为验证码来源
- MySQL 仅承担备份同步角色

### LDPlayer

**默认路径**：`C:\leidian\LDPlayer9`

**ADB 端口**：5555（每多开一台 +2）

**控制台命令**：
```bash
# 获取模拟器列表
dnconsole.exe list2

# 添加模拟器
dnconsole.exe add --name "IG_01"

# 启动模拟器
dnconsole.exe launch --index 0

# 关闭模拟器
dnconsole.exe quit --index 0

# 删除模拟器
dnconsole.exe remove --index 0
```

---

## 📝 更新日志

### 2026-03

**新增**：
- ✅ Instagram 用户 ID 管理功能
- ✅ 共享目录服务
- ✅ 批量安装 APK（分批执行、失败暂停）
- ✅ 复制模拟器（支持批量、名称递增）
- ✅ ADB 自愈功能

**优化**：
- ✅ UI 暖色调设计
- ✅ 日志面板优化（可复制、自动滚动）
- ✅ 设备卡片布局优化（7 列网格）

**清理**：
- ❌ 移除旧批量注册占位入口
- ❌ 移除旧邮箱 API 服务残留
- ❌ 收敛过时文档口径到当前主链路

---

**当前项目是“WPF 控制端 + 本地 HTTP / shared 桥接 + 模拟器脚本工程”的协作系统。** 🚀
