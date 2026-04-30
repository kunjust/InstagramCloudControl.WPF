# AutoJs 控制端 API 接口文档

该文档描述了 WPF 控制端提供的本地 HTTP 接口。AutoJs 脚本通过调用这些接口获取任务分配、接收验证码以及上报状态进度。

- **基础 URL**: `http://127.0.0.1:25565`
- **响应格式**: `JSON`

---

## 1. 获取任务接口 (Get Task)

分配一个可用的邮箱账号并下发注册任务给 AutoJs 设备。

- **URL**: `/api/task`
- **Method**: `GET`

### 请求参数 (Query Parameters)

| 参数名 | 类型 | 必填 | 描述 |
| --- | --- | --- | --- |
| `deviceId` | string | 否 | 设备的唯一标识 (IMEI 或自定义 ID) |
| `index` | int | 否 | 雷电模拟器的索引编号 (如 0, 1, 2) |

### 响应示例 (Response)

**成功分配到任务时：**

```json
{
  "success": true,
  "data": {
    "action": "register",
    "email": "test@outlook.com",
    "password": "yourpassword123",
    "message": "获取任务成功"
  }
}
```

**没有可用账号时（需要等待）：**

```json
{
  "success": true,
  "data": {
    "action": "wait",
    "message": "暂无可用邮箱账号"
  }
}
```

---

## 2. 获取验证码接口 (Get Code)

根据邮箱地址实时获取最新的注册验证码。

- **URL**: `/api/code`
- **Method**: `GET`

### 请求参数 (Query Parameters)

| 参数名 | 类型 | 必填 | 描述 |
| --- | --- | --- | --- |
| `email` | string | 是 | 需要获取验证码的邮箱地址 |

### 响应示例 (Response)

**成功获取到验证码时：**

```json
{
  "success": true,
  "data": {
    "code": "123456",
    "message": "获取验证码成功"
  }
}
```

**尚未收到验证码时（需要继续轮询）：**

```json
{
  "success": true,
  "data": {
    "code": "",
    "message": "暂无验证码或等待状态"
  }
}
```

**缺少参数时：**

```json
{
  "success": false,
  "message": "缺少 email 参数"
}
```

---

## 3. 状态上报接口 (Report Status)

AutoJs 脚本在执行过程中，向控制端上报当前的进度、状态和日志，控制端会在界面上实时更新对应模拟器的显示。

- **URL**: `/api/report`
- **Method**: `POST`
- **Content-Type**: `application/json`

### 请求体 (Body JSON)

| 字段名 | 类型 | 必填 | 描述 |
| --- | --- | --- | --- |
| `deviceId` | string | 否 | 设备的唯一标识 |
| `index` | int | 是 | 模拟器的索引编号，WPF通过它定位界面卡片 |
| `status` | string | 否 | 简短的状态标识 (如 "Running", "Success", "Error") |
| `progress` | int | 否 | 进度百分比 (0-100)，更新进度条 |
| `message` | string | 否 | 详细的状态描述或日志信息 |

**请求体示例：**

```json
{
  "index": 1,
  "status": "Running",
  "progress": 50,
  "message": "正在输入验证码..."
}
```

### 响应示例 (Response)

**上报成功时：**

```json
{
  "success": true,
  "message": "上报成功"
}
```

**上报解析失败时：**

```json
{
  "success": false,
  "message": "处理上报失败: [异常详细信息]"
}
```

---

## 4. 单邮箱领取接口 (Get Single Task)

- **URL**: `/api/task/single`
- **Method**: `GET`
- **说明**: 仅按当前登录用户返回“未出码邮箱”；已出码邮箱不会再次分配。

### 响应示例

**成功领取时：**

```json
{
  "success": true,
  "data": {
    "action": "register",
    "mailboxAccountId": "7c51d8a5-28c4-4da2-9d6a-a7d6e27e8f73",
    "email": "user1@outlook.com",
    "ownerUserId": "2ad9b064-2341-460a-acef-c61a68a8fd9f",
    "message": "获取任务成功"
  }
}
```

**等待时：**

```json
{
  "success": true,
  "data": {
    "action": "wait",
    "ownerUserId": "2ad9b064-2341-460a-acef-c61a68a8fd9f",
    "filterReason": "NO_UNUSED_MAILBOX",
    "message": "当前用户暂无未出码可用邮箱账号"
  }
}
```

**未登录时：**

```json
{
  "success": false,
  "filterReason": "AUTH_REQUIRED",
  "message": "未登录或登录信息失效"
}
```

## 5. filterReason 枚举

| 枚举值 | 含义 | 处理建议 |
| --- | --- | --- |
| `AUTH_REQUIRED` | 当前请求没有可用登录态 | 触发重新登录流程 |
| `NO_UNUSED_MAILBOX` | 当前用户无“未出码且可分配”邮箱 | 进入等待并定时重试 |
| `NO_UNUSED_BENCHMARK` | 当前对标池无可用未使用对标 | 进入等待并定时重试 |

---

## 6. 单对标领取接口 (Get Single Benchmark)

- **URL**: `/api/benchmark/single`
- **兼容 URL**: `/api/benchmark`
- **Method**: `GET`
- **说明**: 每次请求仅返回一个未使用对标，并在同一事务内立即标记为已用，避免并发重复领取。

### 响应示例

**成功领取时：**

```json
{
  "success": true,
  "data": {
    "action": "benchmark",
    "benchmarkId": "b1ed282e-bfca-4f0d-bf24-f5f6cc84f252",
    "benchmarkValue": "@target_account_001",
    "usedAt": "2026-04-01T12:00:00.0000000Z",
    "message": "获取对标成功"
  }
}
```

**等待时：**

```json
{
  "success": true,
  "data": {
    "action": "wait",
    "filterReason": "NO_UNUSED_BENCHMARK",
    "message": "当前暂无可用对标"
  }
}
```
