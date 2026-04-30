# Task Plan: 清理旧 EmailApiService 残留

## Goal
清理仓库中未再参与主流程的旧 `EmailApiService` 及相关文档残留，同时保持当前模拟器管理、邮箱管理、API2 管理和本地 HTTP 服务入口不受影响。

## Current Phase
Phase 5

## Phases
### Phase 1: Requirements & Discovery
- [x] 确认当前用户意图是继续收敛旧邮箱 API 残留
- [x] 识别 `EmailApiService` 的实际调用点、文档引用和潜在依赖
- [x] 将发现记录到 `findings.md`
- **Status:** complete

### Phase 2: Planning & Structure
- [x] 决定清理范围是“删除文件”还是“保留但隔离”
- [x] 确认是否存在文档、规格或代码仍依赖该服务
- [x] 记录决定及理由
- **Status:** complete

### Phase 3: Implementation
- [x] 按决定清理旧 `EmailApiService` 相关残留
- [x] 更新相关文档或说明文案
- [x] 保持现有主功能入口不受影响
- **Status:** complete

### Phase 4: Testing & Verification
- [x] 运行搜索验证没有误删当前主链路依赖
- [x] 运行 `dotnet build`
- [x] 记录验证结果
- **Status:** complete

### Phase 5: Delivery
- [x] 汇总本次改动
- [x] 说明风险和后续建议
- [x] 交付给用户
- **Status:** complete

## Key Questions
1. `EmailApiService` 是否仍被任何当前功能真实调用？
2. 旧邮箱 API 的文档和说明是否还会误导后续维护？

## Decisions Made
| Decision | Rationale |
|----------|-----------|
| 先搜索调用点和文档残留，再决定删除或隔离 | 避免误删仍有真实依赖的代码 |
| 删除 `EmailApiService.cs` 并同步修正文档 | 该服务已无运行时调用，继续保留只会制造误导 |

## Errors Encountered
| Error | Attempt | Resolution |
|-------|---------|------------|
|       | 1       |            |

## Notes
- 更新阶段状态
- 重要发现写入 `findings.md`
- 编译结果写入 `progress.md`
