# Instagram Auto.js API 接口文档

本文档描述了 Instagram 自动化养号脚本客户端所需的服务端 API 接口规范。

## 概述

客户端是运行在 Auto.js V4.1.1 上的 Instagram 自动化涨粉脚本，通过 HTTP 请求与服务端交互，实现：
- 拉取全局配置
- 获取任务（目标用户ID列表）
- 获取语言过滤词库
- 上报执行结果
- 发送心跳保活

**Base URL**: 由客户端 `config.js` 中 `BASE_URL` 配置，例如 `http://your-api-server.com/api`

---

## 接口列表

| 接口 | 方法 | 说明 |
|------|------|------|
| [`/config`](#get-config-获取配置) | GET | 获取全局运行配置 |
| [`/ids`](#get-ids-获取任务-id) | GET | 获取待处理的 Instagram 用户名/ID 列表 |
| [`/lexicon`](#get-lexicon-获取词库) | GET | 获取目标语言过滤词库 |
| [`/report/result`](#post-reportresult-上报结果) | POST | 上报单次关注执行结果 |
| [`/report/heartbeat`](#post-reportheartbeat-心跳) | POST | 发送客户端状态心跳 |

---

## 1. GET `/config` - 获取配置

获取客户端全局运行配置，如果客户端无法连接服务端，会使用本地默认配置降级运行。

### 请求参数

| 参数 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `instance_id` | string | 是 | 客户端设备实例ID（自动生成持久化） |

### 请求示例

```
GET /api/config?instance_id=abc12345-6789-0abc-def1-23456789abc1 HTTP/1.1
Host: your-api-server.com
```

### 响应格式

**成功 (200 OK)**: 返回 JSON 对象，包含以下字段：

| 字段 | 类型 | 必填 | 默认值 | 说明 |
|------|------|------|------|------|
| `targetLang` | string | 否 | `'zh'` | 目标语言代码，用于评论区过滤<br/>`zh`=中文, `en`=英文, `ja`=日文, `ko`=韩文, `ru`=俄文, 等 |
| `maxReels` | int | 否 | `10` | 每次循环处理多少个 Reels 视频 |
| `maxFollowsPerReel` | int | 否 | `2` | 每个 Reels 最多关注多少个用户 |
| `followersLimit` | int | 否 | `10` | 粉丝模式每次最多关注多少个用户 |
| `maxLoops` | int | 否 | `-1` | 最大循环次数，`-1`=无限循环 |
| `dailyFollowLimit` | int | 否 | `50` | 每日最大关注数量限制 |
| `minWaitBetweenActions` | int | 否 | `3000` | 操作间最小等待时间（毫秒） |
| `maxWaitBetweenActions` | int | 否 | `8000` | 操作间最大等待时间（毫秒） |
| `uiTimeout` | int | 否 | `5000` | UI 定位超时时间（毫秒） |
| `uiLongTimeout` | int | 否 | `10000` | UI 长操作定位超时（毫秒） |

### 响应示例

```json
{
  "targetLang": "zh",
  "maxReels": 15,
  "maxFollowsPerReel": 3,
  "followersLimit": 20,
  "maxLoops": -1,
  "dailyFollowLimit": 60,
  "minWaitBetweenActions": 3000,
  "maxWaitBetweenActions": 8000,
  "uiTimeout": 5000,
  "uiLongTimeout": 10000
}
```

### 失败响应

服务端返回非 200 状态码，客户端会重试最多 5 次，失败后使用本地默认配置。

---

## 2. GET `/ids` - 获取任务 ID

获取需要处理的 Instagram 用户名/ID 列表，用于粉丝遍历模式。服务端可以根据负载均衡分配任务给不同设备。

### 请求参数

| 参数 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `instance_id` | string | 是 | 客户端设备实例ID |
| `limit` | int | 否 | 默认 `10` | 请求多少个任务ID |

### 请求示例

```
GET /api/ids?instance_id=abc12345-6789-0abc-def1-23456789abc1&limit=10 HTTP/1.1
```

### 响应格式

**成功 (200 OK)**: 返回 JSON 数组，每个元素是一个任务对象：

| 字段 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `username` | string | 是 | Instagram 用户名 |
| `sampleRate` | float | 否 | 采样率，`0.5`=50%概率关注 |
| `maxScrolls` | int | 否 | 最大滚动次数 |

或者返回简单的字符串数组也可以，客户端兼容两种格式。

### 响应示例（对象数组）

```json
[
  {
    "username": "cnbeta",
    "sampleRate": 0.5,
    "maxScrolls": 20
  },
  {
    "username": "weibo",
    "sampleRate": 0.3,
    "maxScrolls": 15
  }
]
```

### 响应示例（简单数组）

```json
["cnbeta", "weibo", "zhihu"]
```

---

## 3. GET `/lexicon` - 获取词库

获取目标语言的过滤词库，用于更精确的语言检测。客户端会缓存词库 24 小时。

### 请求参数

| 参数 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `lang` | string | 是 | 语言代码，例如 `zh`, `en`, `ja` |

### 请求示例

```
GET /api/lexicon?lang=zh HTTP/1.1
```

### 响应格式

**成功 (200 OK)**: 返回 JSON 对象，目前预留格式，可用于扩展高级语言过滤。当前客户端启发式检测不强制要求词库内容。

### 响应示例

```json
{
  "lang": "zh",
  "keywords": ["的", "是", "我", "了", "在"],
  "stopwords": [],
  "updatedAt": "2024-01-01T00:00:00Z"
}
```

### 缓存策略

- 客户端缓存 24 小时
- 缓存失效后自动重新获取
- 网络失败时，如果有过期缓存仍继续使用

---

## 4. POST `/report/result` - 上报结果

上报单次关注操作的执行结果。

### 请求 Body (JSON)

| 字段 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `instance_id` | string | 是 | 客户端设备实例ID |
| `target_id` | string | 是 | 目标用户ID/用户名 |
| `success` | bool | 是 | 是否关注成功 |
| `message` | string | 否 | 附加信息或错误消息 |
| `timestamp` | int64 | 是 | 时间戳（毫秒） |

### 请求示例

```json
{
  "instance_id": "abc12345-6789-0abc-def1-23456789abc1",
  "target_id": "comment_user",
  "success": true,
  "message": "Followed user from reels comment",
  "timestamp": 1712345678901
}
```

### 响应

状态码 200 表示成功即可，客户端忽略响应内容。

```json
{
  "status": "ok"
}
```

---

## 5. POST `/report/heartbeat` - 心跳

定期发送客户端状态心跳，服务端可用于监控在线设备。

### 请求 Body (JSON)

| 字段 | 类型 | 必填 | 说明 |
|------|------|------|------|
| `instance_id` | string | 是 | 客户端设备实例ID |
| `status` | string | 是 | 当前状态<br/>`running`=运行中<br/>`idle`=空闲<br/>`error`=错误 |
| `timestamp` | int64 | 是 | 时间戳（毫秒） |

### 请求示例

```json
{
  "instance_id": "abc12345-6789-0abc-def1-23456789abc1",
  "status": "running",
  "timestamp": 1712345678901
}
```

### 响应

状态码 200 表示成功即可。

---

## 错误处理

客户端对所有 API 请求都做了容错处理：

- **网络错误 / 非 200 响应**：不会导致脚本崩溃，会使用降级策略继续运行
- **配置获取失败**：重试 5 次，失败使用本地默认配置
- **词库获取失败**：使用过期缓存降级
- **上报失败**：忽略错误，不影响主流程

---

## 设备实例 ID (instance_id)

- 客户端第一次启动时自动生成并持久化到本地存储
- 优先尝试获取 `device.getAndroidId()`
- 获取失败则生成随机 UUID
- 每个设备保持唯一 ID，服务端可据此做统计和负载均衡

---

## 语言代码对照表

| 代码 | 语言 | 检测方式 |
|------|------|------|
| `zh` | 中文 | Unicode 范围 `\u4e00-\u9fa5` |
| `ja` | 日文 | Unicode 范围 `\u3040-\u309f` |
| `ko` | 韩文 | Unicode 范围 `\uac00-\ud7af` |
| `ru` | 俄文 | Unicode 范围 `\u0400-\u04ff` |
| `ar` | 阿拉伯文 | Unicode 范围 `\u0600-\u06ff` |
| `th` | 泰文 | Unicode 范围 `\u0e00-\u0e7f` |
| `hi` | 印地文 | Unicode 范围 `\u0900-\u097f` |
| `en` | 英文 | 词块匹配 + 默认 fallback |
| `es` | 西班牙文 | 特殊字符 + 词块匹配 |
| `fr` | 法文 | 特殊字符 + 词块匹配 |
| `de` | 德文 | 特殊字符 + 词块匹配 |
| `it` | 意大利文 | 词块匹配 |
| `pt` | 葡萄牙文 | 词块匹配 |
| `unknown` | 未知 | 无法识别 |

---

## 客户端调用流程

```
启动
  ↓
获取配置 (configApi.getConfig)
  ↓ (失败5次 → 降级本地默认)
  ↓
进入循环
  ↓
发送心跳 (reporter.sendHeartbeat "running")
  ↓
执行 粉丝遍历模式
  ↓
随机休眠 10-20 秒
  ↓
执行 Reels 评论区关注模式
  ↓
随机休眠 20-40 秒
  ↓
循环 → 直到达到 maxLoops
  ↓
发送心跳 "idle" 结束
```

---
