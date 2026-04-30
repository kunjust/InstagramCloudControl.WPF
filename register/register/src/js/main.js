importClass(java.io.BufferedReader);
importClass(java.io.InputStreamReader);
importClass(java.io.OutputStreamWriter);
importClass(java.net.HttpURLConnection);
importClass(java.net.URL);

/**
 * Instagram 自动化注册 - EasyClick 脚本
 * 配合 WPF 控制端
 */

// ========== 全局配置 ==========
var BASE_URL = "http://10.0.2.2:25565"; // 默认，随后会从 UI 配置加载
var DEVICE_INDEX = 0;
var DEVICE_ID = "default";
var IS_RUNNING = true;

// ========== 工具函数 ==========

/**
 * 随机等待 min ~ max 毫秒
 */
function randomWait(min, max) {
    var waitMs = parseInt(Math.floor(Math.random() * (max - min + 1)) + min);
    sleep(waitMs);
}

/**
 * 简单 JSON 序列化
 */
function jsonStringify(obj) {
    if (obj === null) return "null";
    if (obj === undefined) return "undefined";
    if (typeof obj === "string") return '"' + obj.replace(/"/g, '\\"') + '"';
    if (typeof obj === "number" || typeof obj === "boolean") return String(obj);
    if (obj instanceof Array) {
        var arr = [];
        for (var i = 0; i < obj.length; i++) {
            arr.push(jsonStringify(obj[i]));
        }
        return "[" + arr.join(",") + "]";
    }
    var pairs = [];
    for (var key in obj) {
        if (Object.prototype.hasOwnProperty.call(obj, key)) {
            pairs.push('"' + key + '":' + jsonStringify(obj[key]));
        }
    }
    return "{" + pairs.join(",") + "}";
}

/**
 * 解析 JSON 字符串为 JS 对象 - 使用 eval
 */
function parseJson(jsonStr) {
    var obj;
    eval('obj = (' + jsonStr + ')');
    return obj;
}

/**
 * HTTP GET 请求
 */
function httpGet(url, callback) {
    logd("GET " + url);
    try {
        var urlObj = new URL("" + url);
        var conn = urlObj.openConnection();
        conn.setRequestMethod("GET");
        conn.setRequestProperty("Content-Type", "application/json");
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(10000);

        var responseCode = parseInt(conn.getResponseCode());
        if (responseCode !== 200) {
            if (callback) {
                callback(null);
            }
            return;
        }

        var reader = new BufferedReader(new InputStreamReader(conn.getInputStream()));
        var line;
        var body = "";
        while ((line = reader.readLine()) != null) {
            body += "" + line;
        }
        reader.close();
        conn.disconnect();

        var data = parseJson(body);
        if (callback) {
            callback(data);
        }
    } catch(e) {
        loge("GET 异常: " + e);
        if (callback) {
            callback(null);
        }
    }
}

/**
 * HTTP POST 请求
 */
function httpPost(url, bodyObj, callback) {
    logd("POST " + url);
    try {
        var jsonBody = jsonStringify(bodyObj);
        var urlObj = new URL("" + url);
        var conn = urlObj.openConnection();
        conn.setRequestMethod("POST");
        conn.setRequestProperty("Content-Type", "application/json; charset=utf-8");
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(10000);
        conn.setDoOutput(true);

        var writer = new OutputStreamWriter(conn.getOutputStream());
        writer.write(jsonBody);
        writer.flush();
        writer.close();

        var responseCode = parseInt(conn.getResponseCode());
        conn.disconnect();

        if (callback) {
            callback(responseCode === 200);
        }
    } catch(e) {
        loge("POST 异常: " + e);
        if (callback) {
            callback(false);
        }
    }
}

// ========== 业务接口调用 ==========

/**
 * 初始化配置与环境
 */
function initEnvironment() {
    try {
        var devId = device.getAndroidId();
        DEVICE_ID = (devId == null || devId == undefined) ? "default" : ("" + devId);
    } catch(e) {}

    // 尝试从 C# 中控传入参数获取 Index
    try {
        var taskInfo = getCenterTaskInfo();
        if (taskInfo && taskInfo.index !== undefined) {
            DEVICE_INDEX = parseInt(taskInfo.index);
        }
    } catch(e) {}

    // 优先读取用户配置的 IP
    var configuredIp = readConfigString("api_ip");
    if (configuredIp && configuredIp.trim().length > 0) {
        var ip = configuredIp.trim();
        if (!ip.startsWith("http://")) {
            ip = "http://" + ip;
        }
        BASE_URL = ip + ":25565";
        logd("使用用户配置的 IP: " + BASE_URL);
    } else {
        // 默认使用 10.0.2.2（模拟器访问宿主机的默认 IP）
        BASE_URL = "http://10.0.2.2:25565";
        logd("未配置 IP，使用默认地址: " + BASE_URL);
    }

    logd("当前设备ID: " + DEVICE_ID + ", Index: " + DEVICE_INDEX);
}

/**
 * 上报进度
 */
function reportProgress(progress, statusMsg) {
    var url = BASE_URL + "/api/report";
    var payload = {
        deviceId: DEVICE_ID,
        index: DEVICE_INDEX,
        status: "注册中",
        progress: progress,
        message: statusMsg
    };
    httpPost(url, payload, null);
    logd("[进度 " + progress + "%] " + statusMsg);
}

/**
 * 上报注册结果
 */
function reportRegistrationResult(success, email, username, password, message) {
    var url = BASE_URL + "/api/report/registration";
    var payload = {
        success: success,
        email: email,
        username: username,
        password: password,
        birthday: "1995-01-01", // MVP 写死
        device_name: "Sim_" + DEVICE_INDEX,
        message: message,
        index: DEVICE_INDEX
    };
    httpPost(url, payload, function() {
        logd("注册结果上报完成");
    });
}

/**
 * 获取邮箱任务
 */
function fetchRegistrationTask(callback) {
    reportProgress(10, "正在向中控请求可用邮箱...");
    httpGet(BASE_URL + "/api/task/single", function(res) {
        if (res && res.success && res.data && res.data.action === "register") {
            reportProgress(20, "成功获取邮箱: " + res.data.email);
            callback(res.data.email);
        } else {
            var msg = (res && res.data && res.data.message) ? res.data.message : "无可用邮箱或未登录";
            reportProgress(0, "获取任务失败: " + msg);
            callback(null);
        }
    });
}

/**
 * 同步方式获取验证码（阻塞当前线程）
 * 返回获取到的验证码字符串，超时或失败返回 null
 */
function pollVerificationCodeSync(email, timeoutSec) {
    reportProgress(50, "正在等待验证码 (最大 " + timeoutSec + " 秒)...");
    var startTime = time();
    var pollInterval = 10000; // 每10秒查询一次

    while (IS_RUNNING) {
        var elapsed = (time() - startTime) / 1000;
        if (elapsed > timeoutSec) {
            reportProgress(50, "等待验证码超时");
            return null;
        }

        var url = BASE_URL + "/api/code?email=" + encodeURIComponent(email);
        var resCode = null;
        
        // 发起同步请求
        try {
            var urlObj = new URL("" + url);
            var conn = urlObj.openConnection();
            conn.setRequestMethod("GET");
            conn.setRequestProperty("Content-Type", "application/json");
            conn.setConnectTimeout(5000);
            conn.setReadTimeout(5000);

            var responseCode = parseInt(conn.getResponseCode());
            if (responseCode === 200) {
                var reader = new BufferedReader(new InputStreamReader(conn.getInputStream()));
                var line;
                var body = "";
                while ((line = reader.readLine()) != null) {
                    body += "" + line;
                }
                reader.close();
                
                var res = parseJson(body);
                if (res && res.success && res.data && res.data.code && res.data.code.length > 0) {
                    resCode = res.data.code;
                }
            }
            conn.disconnect();
        } catch(e) {
            logd("同步获取验证码异常: " + e);
        }

        if (resCode) {
            reportProgress(60, "获取到验证码: " + resCode);
            return resCode;
        }

        logd("暂无验证码，继续等待...");
        sleep(pollInterval);
    }
    
    return null;
}

// ========== 核心 UI 自动化流 ==========

/**
 * 点击某个文本的节点
 */
function clickByText(txt) {
    var node = textMatch("(?i).*" + txt + ".*").getOneNodeInfo(2000);
    if (node) {
        clickPoint(parseInt(node.bounds.left + (node.bounds.right - node.bounds.left) / 2),
                   parseInt(node.bounds.top + (node.bounds.bottom - node.bounds.top) / 2));
        return true;
    }
    return false;
}

/**
 * 输入文本
 */
function inputText(txt) {
    var node = clz("android.widget.EditText").getOneNodeInfo(2000);
    if (node) {
        node.inputText(txt);
        return true;
    }
    return false;
}

/**
 * Instagram 注册主流程
 */
function startInstagramRegistration(email) {
    reportProgress(30, "启动 Instagram...");
    utils.openApp("com.instagram.android");
    randomWait(5000, 8000);

    // 1. 点击创建新账号 (Create new account)
    reportProgress(35, "查找创建账号按钮");
    if (!clickByText("Create new account|新建|注册|创建|立即开始")) {
        // 可能已经在注册页或其他页面，尝试点击
        logd("未找到 Create new account，可能已经在注册页面");
    }
    randomWait(3000, 4000);

    // 2. 使用邮箱注册
    if (clickByText("Sign up with email|使用邮箱|Email")) {
        randomWait(2000, 3000);
    }

    // 3. 输入邮箱
    reportProgress(40, "输入邮箱地址");
    var emailInput = clz("android.widget.EditText").getOneNodeInfo(5000);
    if (emailInput) {
        emailInput.inputText(email);
        randomWait(1000, 2000);
        // 点击 Next (下一步)
        clickByText("Next|下一步|继续");
        randomWait(5000, 8000);
    } else {
        reportRegistrationResult(false, email, "", "", "无法找到邮箱输入框");
        return;
    }

    // 4. 等待验证码
    var code = pollVerificationCodeSync(email, 180);
    if (!code) {
        reportRegistrationResult(false, email, "", "", "验证码接收超时");
        return;
    }

    // 5. 输入验证码
    reportProgress(65, "输入验证码");
    var codeInput = clz("android.widget.EditText").getOneNodeInfo(5000);
    if (codeInput) {
        codeInput.inputText(code);
        randomWait(1000, 2000);
        clickByText("Next|下一步");
        randomWait(8000, 12000);
    }

    // 6. 设置密码 (移除姓名设置)
    reportProgress(70, "设置密码");
    randomWait(3000, 5000);
    
    var username = "user_" + Date.now(); // 默认名字
    var pwd = "A" + Date.now() + "b@!";
    var pwdInput = clz("android.widget.EditText").getOneNodeInfo(5000);
    if (pwdInput) {
        pwdInput.inputText(pwd);
        randomWait(1000, 2000);
        clickByText("Next|下一步");
        randomWait(5000, 8000);
    } else {
        reportRegistrationResult(false, email, "", "", "未找到密码输入框");
        return;
    }

    // 8. 设置出生日期 (25-35岁)
    reportProgress(85, "设置出生日期");
    randomWait(3000, 5000);
    
    // 随机计算出生年份 (当前年份 - (25到35之间的随机数))
    var currentYear = new Date().getFullYear();
    var age = Math.floor(Math.random() * 11) + 25; // 25 to 35
    var targetYear = currentYear - age;
    
    // Instagram 的日期选择通常是三个滚轮（NumberPicker），一般第三个是年份
    var yearPicker = clz("android.widget.NumberPicker").index(0).getOneNodeInfo(5000);
    if (yearPicker) {
        logd("找到年份滚轮，准备滑动 " + age + " 次");
        // 计算滚轮的中心点和上下边界
        var x = parseInt(yearPicker.bounds.left + (yearPicker.bounds.right - yearPicker.bounds.left) / 2);
        var topY = parseInt(yearPicker.bounds.top);
        var bottomY = parseInt(yearPicker.bounds.bottom);
        
        // 向下滑动以减小年份（手指从上往下拨动滚轮）
        for (var i = 0; i < age; i++) {
            // EasyClick 中全局方法为 swipeToPoint(startX, startY, endX, endY, duration)
            // 从滚轮的偏上方滑到偏下方
            swipeToPoint(x, topY + 10, x, bottomY - 10, 300);
            sleep(100); // 稍微停顿，让滚轮动画结束，防止滑动重叠被判定为惯性快滑
        }
        logd("年份滑动完成，点击设置按钮");
        randomWait(1000, 2000);
        // Instagram 原生日期选择弹窗的“设置/确定”按钮通常是底部的 Button，
        // 它的文字可能是 "Set", "SET", "设置", "OK", "确定" 等，或者是系统默认的 dialog 确定按钮。
        // 这里采用更广泛的文字匹配，或者直接点击界面上的“确定”类型的按钮
        var setBtn = textMatch("(?i).*(Set|设置|OK|确定).*").clz("android.widget.Button").getOneNodeInfo(2000);
        if (setBtn) {
            logd("找到了明确的设置/确定按钮并点击");
            clickPoint(parseInt(setBtn.bounds.left + (setBtn.bounds.right - setBtn.bounds.left) / 2),
                       parseInt(setBtn.bounds.top + (setBtn.bounds.bottom - setBtn.bounds.top) / 2));
        } else {
            logd("未能通过特定文字找到设置按钮，尝试直接点击弹窗中靠右下的 Button");
            // Android 原生日期弹窗通常有两个 Button（取消、确定），确定按钮一般在最后（靠右）
            var buttons = clz("android.widget.Button").getNodeInfo(2000);
            if (buttons && buttons.length > 0) {
                // 取最后一个 Button，大概率是确定/Set
                var lastBtn = buttons[buttons.length - 1];
                clickPoint(parseInt(lastBtn.bounds.left + (lastBtn.bounds.right - lastBtn.bounds.left) / 2),
                           parseInt(lastBtn.bounds.top + (lastBtn.bounds.bottom - lastBtn.bounds.top) / 2));
            } else {
                // 如果实在没找到按钮，可能是自定义控件，降级回旧方法或直接点屏幕右下角预估位置
                clickByText("Set|设置|OK|确定");
            }
        }
        
        logd("等待弹窗关闭并点击下一步");
        randomWait(2000, 3000);
        // 然后点击主页面的“下一步” (Next)
        clickByText("Next|下一步");
    } else {
        // 如果没找到滚轮，尝试直接点击下一步
        logd("未找到日期滚轮，尝试直接点击下一步");
        clickByText("Next|下一步");
    }
    randomWait(5000, 8000);

    // 9. 确认用户名
    reportProgress(85, "确认用户名");
    clickByText("Next|下一步");
    randomWait(5000, 8000);
    clickByText("Next|下一步");
    randomWait(5000, 8000);

    // 10. 同意条款
    reportProgress(90, "同意服务条款");
    
    // 等待界面彻底加载平稳
    randomWait(2000, 3000);
    
    // 复刻原 Auto.js 项目中的多重尝试点击策略
    var clickSuccess = false;
    var maxClickAttempts = 3;
    var clickAttempts = 0;
    
    while (clickAttempts < maxClickAttempts && !clickSuccess) {
        clickAttempts++;
        logd("第 " + clickAttempts + " 次尝试点击同意按钮...");
        
        var agreeBtn = textMatch("(?i).*(I agree|同意|我同意|同意并继续).*").getOneNodeInfo(2000);
        if (!agreeBtn) {
            agreeBtn = descMatch("(?i).*(I agree|同意|我同意|同意并继续).*").getOneNodeInfo(1000);
        }
        
        if (agreeBtn) {
            logd("找到同意按钮，准备点击");
            
            // 策略 1: 尝试点击自带的 click()
            try {
                agreeBtn.click();
            } catch(e) {}
            randomWait(500, 800);
            
            // 策略 2: 尝试点击父控件 (Auto.js 旧脚本逻辑)
            var parent = agreeBtn.parent();
            for (var p = 0; p < 3; p++) {
                if (parent) {
                    try { parent.click(); } catch(e) {}
                    parent = parent.parent();
                }
            }
            randomWait(500, 800);
            
            // 策略 3: 提取坐标点硬击
            var cx = parseInt(agreeBtn.bounds.left + (agreeBtn.bounds.right - agreeBtn.bounds.left) / 2);
            var cy = parseInt(agreeBtn.bounds.top + (agreeBtn.bounds.bottom - agreeBtn.bounds.top) / 2);
            clickPoint(cx, cy);
        } else {
            logd("本轮未找到同意按钮");
        }
        
        // 快速检测页面是否发生了跳转（原 Auto.js 脚本逻辑：检测按钮是否消失）
        var checkStartTime = new Date().getTime();
        while (new Date().getTime() - checkStartTime < 3000) {
            sleep(500);
            var stillHasAgree = textMatch("(?i).*(I agree|同意|我同意|同意并继续).*").getOneNodeInfo(500) || 
                                descMatch("(?i).*(I agree|同意|我同意|同意并继续).*").getOneNodeInfo(500);
            
            if (!stillHasAgree) {
                clickSuccess = true;
                logd("同意按钮已消失，页面跳转成功！");
                break;
            }
        }
        
        if (!clickSuccess) {
            logd("页面未跳转，准备重试...");
            // 如果是因为没露出按钮，向上滑动一下
            swipeToPoint(300, 800, 300, 200, 800);
            randomWait(1000, 2000);
        }
    }
    
    // 如果全部点击后仍然未消失，祭出最后的系统按键和底层物理敲击兜底
    if (!clickSuccess) {
        logd("触发终极保底操作...");
        try {
            java.lang.Runtime.getRuntime().exec("input keyevent 66"); // ENTER
            java.lang.Runtime.getRuntime().exec("input keyevent 23"); // DPAD_CENTER
            java.lang.Runtime.getRuntime().exec("input tap 360 1150"); 
            java.lang.Runtime.getRuntime().exec("input tap 540 1800"); 
        } catch(e) {}
    }
    
    randomWait(15000, 25000); // 注册真正写入后台并跳到首页需要很长的时间，多等一会

    // 完成注册
    reportProgress(100, "注册流程结束，上报结果");
    reportRegistrationResult(true, email, username, pwd, "注册成功");
    
    sleep(3000);
    IS_RUNNING = false;
}

// ========== 脚本入口 ==========

function main() {
    logd("====== 开始 Instagram 注册任务 ======");
    if (!autoServiceStart(3)) {
        loge("自动化服务启动失败，退出");
        exit();
        return;
    }

    initEnvironment();

    fetchRegistrationTask(function(email) {
        if (email) {
            startInstagramRegistration(email);
        } else {
            logd("没有获取到任务，脚本退出");
            IS_RUNNING = false;
        }
    });

    // 保持存活，直到异步回调完成
    while(IS_RUNNING) {
        sleep(1000);
    }
    
    logd("====== 注册任务结束 ======");
}

function autoServiceStart(time) {
    for (var i = 0; i < time; i++) {
        if (isServiceOk()) {
            return true;
        }
        startEnv();
        if (isServiceOk()) return true;
    }
    return isServiceOk();
}

main();