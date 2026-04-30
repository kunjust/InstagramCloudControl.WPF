# Findings & Decisions

## Requirements
- 继续收口旧 `EmailApiService` 及其相关残留。
- 不能影响当前模拟器管理、邮箱管理、API2 管理和本地 HTTP 主链路。

## Research Findings
- 上一轮清理后，`MainWindowViewModel` 中对旧 `EmailApiService` 的注册占位调用已经移除。
- 当前 `src/InstagramCloudControl.WPF/` 内已无 `EmailApiService` 运行时调用点，服务文件已删除。
- 主界面的旧“批量注册”按钮和说明弹窗已经删除，UI 与当前支持边界已基本一致。
- `PROJECT_DOCUMENTATION.md` 已对齐当前真实结构：主入口、子窗口、服务层、项目级文档列表、对标入口文案均已更新。
- `PROJECT_HANDOFF.md` 已将邮箱与验证码链路口径切换为 SQLite + Outlook/Graph 轮询主链路。
- 仓库级文档仍存在大量旧邮箱 API 描述，主要集中在 `PROJECT_DOCUMENTATION.md` 与 `PROJECT_HANDOFF.md`。
- 当前旧邮箱 API 地址 `http://162.251.92.8:3000` 已从运行时代码移除，仅应作为历史背景看待。
- `EmailManagementApiService` 也已确认无任何运行时引用，可以安全删除。
- `5000` 端口基础 API 仍由 `ApiService`、共享配置和登录链路使用，因此本轮仅删除未使用的邮箱管理过渡层，不改动 `ApiService`。
- `MainWindowViewModel` 已完成第一阶段安全拆分：日志、统计、BusyState 已提取到独立子 ViewModel。
- 当前拆分方式采用“内部子 ViewModel + 主 ViewModel 兼容代理”，因此 XAML 绑定和 `AppSession.MainViewModel` 外部调用暂时无需修改。
- `MainWindowViewModel` 已完成第二阶段拆分：模拟器集合、视图、搜索过滤和在线统计已提取到 `SimulatorListViewModel`。
- 当前主 ViewModel 仍保留 `Simulators`、`SimulatorsView`、`SearchText`、`OnlineCount`、`TotalCount` 兼容代理，因此 UI 绑定和服务访问暂时不受影响。
- `MainWindowViewModel` 已完成第三阶段拆分：批量添加、全部启动、全部停止、全部删除、复制、批量安装等重操作编排已下沉到 `SimulatorBatchWorkflowService`。
- 当前主 ViewModel 在这些批量流程上已基本退化为“参数组装 + 委托调用”，后续继续拆单设备操作会更顺。
- `MainWindowViewModel` 已完成第四阶段拆分：单设备启动、停止、删除、安装、卸载、配置修改已下沉到 `SimulatorDeviceWorkflowService`。
- 当前主 ViewModel 剩余较重部分主要集中在环境初始化、窗口级文件/目录选择、子窗口打开和少量协调逻辑。
- `MainWindowViewModel` 已完成第五阶段拆分：环境状态已提取到 `EnvironmentPanelViewModel`，环境流程已下沉到 `EnvironmentWorkflowService`，邮箱/API2 窗口打开已下沉到 `MainWindowNavigationService`。
- 当前主 ViewModel 主要承担兼容代理、定时器编排、日志入口和少量壳层协调，已经接近“主协调器”形态。

## Technical Decisions
| Decision | Rationale |
|----------|-----------|
| 继续对 `EmailApiService` 做残留收口 | 该服务已脱离主流程，继续保留容易误导维护者 |
| 同步对齐 `PROJECT_DOCUMENTATION.md` 与 `PROJECT_HANDOFF.md` | 这两份文档最容易被后续维护者当作当前架构依据 |
| 优先清理运行时代码和项目文档，不改历史规格记录 | `.trae/specs/` 代表历史变更过程，直接修改会破坏追溯性 |
| 同步更新 `PROJECT_HANDOFF.md` 与 `PROJECT_DOCUMENTATION.md` | 这两份文档最容易被后续维护者当作当前架构依据 |
| 删除 `EmailManagementApiService.cs`，但保留 `ApiService` | 前者已无引用，后者仍承担登录和 5000 基础 API 能力 |
| 拆 `MainWindowViewModel` 第一刀先抽日志、统计、BusyState | 这三块与模拟器重操作耦合最弱，适合低风险起步 |
| 第二刀先抽模拟器列表状态，不先碰批量操作 | 列表状态能独立验证，且比批量安装/复制/删除回归风险更低 |
| 第三刀先抽批量工作流，不先动单设备操作和配置弹窗 | 单设备操作仍与页面细节强耦合，批量工作流更适合先服务化 |
| 第四刀继续抽单设备操作，但保留文件/目录选择与子窗口打开在主 VM | 这样可以最大限度缩小主 VM，同时不一次性引入过多 UI 抽象 |
| 第五刀再抽环境流程与窗口导航 | 这能进一步收缩主 VM，同时保持现有 XAML 绑定和 code-behind 事件不变 |

## Issues Encountered
| Issue | Resolution |
|-------|------------|
| 会话恢复脚本未输出有效上下文 | 改为基于当前仓库状态继续建立新的计划文件 |
| `EnvironmentWorkflowService` 初版使用 `out _` 触发编译错误 | 改为显式 `out string _` 后重新构建通过 |

## Resources
- `src/InstagramCloudControl.WPF/ViewModels/MainWindowViewModel.cs`
- `PROJECT_DOCUMENTATION.md`
- `PROJECT_HANDOFF.md`
- `src/InstagramCloudControl.WPF/MainWindow.xaml`
- `.trae/specs/retire-legacy-register-flow-residue/`

## Visual/Browser Findings
- 无
