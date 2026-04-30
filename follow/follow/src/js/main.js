importClass(java.io.BufferedReader);
importClass(java.io.InputStreamReader);
importClass(java.io.OutputStreamWriter);
importClass(java.net.HttpURLConnection);
importClass(java.net.URL);

/**
 * Instagram 批量关注 - EasyClick 脚本
 * 配合 WPF 控制端
 * 方案A：从 Reels 推荐流 → 进作者粉丝列表 → 筛选关注
 */

// ========== 全局配置 ==========
// WPF 控制端服务地址 (模拟器内访问宿主机)
var BASE_URL = "http://192.168.10.2:25565";
// 当前实例ID (用设备ID，每个模拟器一个实例)
var INSTANCE_ID = "default";
try {
    // 尝试获取设备ID，如果API不存在就用默认
    var devId = device.getAndroidId();
    INSTANCE_ID = (devId == null || devId == undefined) ? "default" : ("" + devId);
} catch(e) {
    logd("获取设备ID失败，使用默认instanceId: default");
}

// ========== 全局变量 ==========
var config = null;
var lexicon = null;
var followedCount = 0;
var isRunning = true;

// ========== 工具函数 ==========

/**
 * 随机等待 min ~ max 毫秒
 */
function randomWait(min, max) {
    var waitMs = parseInt(Math.floor(Math.random() * (max - min + 1)) + min);
    logd("随机等待 " + waitMs + " ms");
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
        if (obj.hasOwnProperty(key)) {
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
 * GET 请求 - 使用 Java 原生 HttpURLConnection 同步
 */
function httpGet(url, callback) {
    logd("GET " + url);
    toast("GET " + url);
    try {
        var urlObj = new URL("" + url);
        var conn = urlObj.openConnection();
        conn.setRequestMethod("GET");
        conn.setRequestProperty("Content-Type", "application/json");
        conn.setConnectTimeout(10000);
        conn.setReadTimeout(10000);

        var responseCode = parseInt(conn.getResponseCode());
        logd("responseCode: " + responseCode);

        var reader = new BufferedReader(new InputStreamReader(conn.getInputStream()));
        var line;
        var body = "";
        while ((line = reader.readLine()) != null) {
            body += "" + line;
        }
        reader.close();
        conn.disconnect();

        logd("response body: " + body);

        if (responseCode !== 200) {
            loge("HTTP 错误 " + responseCode);
            toast("HTTP 错误 " + responseCode);
            callback(null);
            return;
        }

        var data;
        try {
            data = parseJson(body);
        } catch(e) {
            loge("JSON 解析失败");
            logd("body = " + body);
            toast("JSON 解析失败");
            callback(null);
            return;
        }
        logd("JSON 解析成功");
        callback(data);

    } catch(e) {
        loge("GET 异常");
        toast("GET 异常");
        callback(null);
    }
}

/**
 * POST 请求 - 使用 Java 原生 HttpURLConnection 同步
 */
function httpPost(url, bodyObj, callback) {
    logd("POST " + url);
    toast("POST " + url);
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
        logd("responseCode: " + responseCode);
        conn.disconnect();

        if (callback) {
            callback(responseCode === 200);
        }

    } catch(e) {
        loge("POST 异常");
        toast("POST 异常");
        if (callback) {
            callback(false);
        }
    }
}

/**
 * 检查文本是否包含任意一个关键词
 */
function containsAny(text, words) {
    if (!text || !words || words.length === 0) {
        return false;
    }
    var lowerText = text.toLowerCase();
    var len = words.length;
    for (var i = 0; i < len; i++) {
        var word = words[i].toLowerCase();
        if (lowerText.indexOf(word) !== -1) {
            logd("匹配到关键词: " + word);
            return true;
        }
    }
    return false;
}

/**
 * 滚动屏幕向下 (找粉丝/找下一个)
 */
function scrollDown() {
    var h = parseInt(device.getScreenHeight());
    var w = parseInt(device.getScreenWidth());
    // 从下往上滑 = 内容向下滚动
    gesture([
        { x: parseInt(w / 2), y: parseInt(h * 0.8), delay: 100 },
        { x: parseInt(w / 2), y: parseInt(h * 0.2), delay: 200 }
    ]);
    randomWait(500, 1000);
}

/**
 * 等待并点击 - 基于坐标找色/图色
 * 返回是否点击成功
 */
function waitAndClick(img, timeout) {
    timeout = timeout || (config ? parseInt(config.uiTimeout) : 5000);
    var result = image.findImageOnce(img);
    if (!result) {
        return false;
    }
    click(parseInt(result.x), parseInt(result.y));
    randomWait(1000, 2000);
    return true;
}

// ========== 核心业务逻辑 ==========

/**
 * 检查当前页面是否有蓝V认证
 * 返回 true = 是蓝V，应该跳过
 */
function hasBlueCheck() {
    // 这里需要根据实际截图找蓝V图标坐标
    // MVP 版本：请根据实际界面调整找图参数
    var blueCheckImage = image.loadImageFromSDcard(
        "/sdcard/instagram/badges/blue_check.png"
    );
    if (!blueCheckImage) {
        logd("⚠ 未找到蓝V模板图片，跳过蓝V检测 (MVP 提示请添加模板)");
        return false;
    }
    var result = image.findImageOnce(blueCheckImage);
    return result !== null;
}

/**
 * OCR 识别个人简介区域
 * 返回识别出的文字
 */
function recognizeBio() {
    // 这里需要根据实际界面调整区域坐标
    // MVP 默认：个人简介大概在屏幕中上部
    var h = parseInt(device.getScreenHeight());
    var w = parseInt(device.getScreenWidth());
    // 区域: 左 上 右 下
    var rect = {
        left: parseInt(w * 0.15),
        top: parseInt(h * 0.35),
        right: parseInt(w * 0.85),
        bottom: parseInt(h * 0.55)
    };
    // OCR 识别
    var result = ocr.recognize(rect);
    if (!result || parseInt(result.length) === 0) {
        return "";
    }
    // 拼接所有文字
    var text = "";
    var len = parseInt(result.length);
    for (var i = 0; i < len; i++) {
        if (i > 0) text += " ";
        text += "" + result[i].text;
    }
    logd("OCR 识别结果: " + text);
    return text;
}

/**
 * 点击关注按钮
 */
function clickFollowButton(callback) {
    // 找关注按钮，需要根据实际界面调整
    // 通常在用户名下方
    var followImage = image.loadImageFromSDcard(
        "/sdcard/instagram/buttons/follow.png"
    );
    if (!followImage) {
        logd("⚠ 未找到关注按钮模板，假设未关注，尝试点击固定位置");
        var w = parseInt(device.getScreenWidth());
        var h = parseInt(device.getScreenHeight());
        click(parseInt(w * 0.5), parseInt(h * 0.65));
        randomWait(1000, 2000);
        callback(true);
        return;
    }
    var result = image.clickImage(followImage);
    callback(result);
}

/**
 * 处理单个粉丝
 * callback(success) 处理完回调
 */
function processOneFan(callback) {
    logd("===== 开始处理单个粉丝 =====");

    // 等待页面加载
    randomWait(1000, 2000);

    // 1. 检测蓝V
    if (hasBlueCheck()) {
        logd("➡ 跳过: 蓝V认证用户");
        back();
        randomWait(500, 1000);
        callback(false);
        return;
    }

    // 2. 滚动让简介完全显示
    scrollDown();
    randomWait(500, 1000);

    // 3. OCR 识别简介
    var bioText = recognizeBio();

    // 4. 停用词过滤
    if (containsAny(bioText, lexicon.stopwords)) {
        logd("➡ 跳过: 包含停用词");
        back();
        randomWait(500, 1000);
        callback(false);
        return;
    }

    // 5. 关键词过滤
    if (!containsAny(bioText, lexicon.keywords)) {
        logd("➡ 跳过: 不包含目标关键词");
        back();
        randomWait(500, 1000);
        callback(false);
        return;
    }

    // 6. 提取用户名 (MVP 简化处理)
    var username = "unknown_" + Date.now();
    logd("✅ 符合条件，准备关注: " + username);

    // 7. 点击关注
    clickFollowButton(function(success) {
        if (success) {
            followedCount++;
            reportResult(username, true, "关注成功 - 匹配关键词", function() {
                logd("✅ 关注成功，累计已关注: " + followedCount);

                // 检查每日上限
                if (followedCount >= parseInt(config.dailyFollowLimit)) {
                    logd("🛑 已达到每日关注上限 " + config.dailyFollowLimit + "，停止脚本");
                    sendHeartbeat("idle-daily-limit", function() {
                        isRunning = false;
                        back();
                        callback(true);
                    });
                    return;
                }
            });
        }

        // 8. 随机等待
        randomWait(parseInt(config.minWaitBetweenActions), parseInt(config.maxWaitBetweenActions));

        // 9. 返回粉丝列表
        back();
        randomWait(500, 1000);

        callback(success);
    });
}

/**
 * 处理单个 Reels
 */
function processOneReel(callback) {
    logd("===== 开始处理单个 Reels =====");

    var followedInThisReel = 0;

    // 1. 点击 Reels 右下角头像 → 进作者主页
    var w = parseInt(device.getScreenWidth());
    var h = parseInt(device.getScreenHeight());
    click(parseInt(w * 0.86), parseInt(h * 0.86)); // 右下角头像位置
    waitForPageLoad(parseInt(config.uiTimeout), function() {
        randomWait(1000, 2000);

        // 2. 点击 "粉丝" 进粉丝列表
        click(parseInt(w * 0.3), parseInt(h * 0.5));
        waitForPageLoad(parseInt(config.uiTimeout), function() {
            randomWait(1000, 2000);

            // 3. 循环处理粉丝
            function processNextFan() {
                if (!isRunning || followedInThisReel >= parseInt(config.maxFollowsPerReel)) {
                    // 处理完了，返回
                    back(); // 退出粉丝列表
                    randomWait(500, 1000);
                    back(); // 退出作者主页
                    randomWait(500, 1000);
                    // 滑动到下一个 Reels
                    scrollDown();
                    randomWait(1000, 2000);
                    logd("===== 本 Reels 完成，关注了 " + followedInThisReel + " 个 =====");
                    callback();
                    return;
                }

                processOneFan(function(followed) {
                    if (followed) {
                        followedInThisReel++;
                    }
                    // 滚动到下一个粉丝
                    if (isRunning && followedInThisReel < parseInt(config.maxFollowsPerReel)) {
                        scrollDown();
                    }
                    // 处理下一个
                    setTimeout(processNextFan, 100);
                });
            }

            processNextFan();
        });
    });
}

/**
 * 等待页面加载
 */
function waitForPageLoad(timeoutMs, callback) {
    timeoutMs = timeoutMs || 5000;
    var startTime = Date.now();
    function check() {
        if (Date.now() - startTime >= timeoutMs) {
            callback();
            return;
        }
        setTimeout(check, 500);
    }
    check();
}

/**
 * 主循环
 */
function mainLoop() {
    var loopCount = 0;

    function nextLoop() {
        if (!isRunning) return;

        sendHeartbeat("running", function() {
            logd("\n===== 开始第 " + (loopCount + 1) + " 轮 =====");

            // 检查最大循环次数
            if (parseInt(config.maxLoops) !== -1 && loopCount >= parseInt(config.maxLoops)) {
                logd("🛑 已达到最大循环次数 " + config.maxLoops + "，停止脚本");
                sendHeartbeat("idle-max-loops", function() {
                    return;
                });
                return;
            }

            // 处理 maxReels 个 Reels
            var reelIndex = 0;
            function nextReel() {
                if (!isRunning || reelIndex >= parseInt(config.maxReels)) {
                    // 一轮完成，休息
                    loopCount++;
                    if (isRunning) {
                        logd("\n===== 第 " + loopCount + " 轮完成，休息 1~3 分钟 =====");
                        sendHeartbeat("idle-break", function() {
                            randomWait(60000, 180000);
                            setTimeout(nextLoop, 100);
                        });
                    }
                    return;
                }

                logd("\n--- 处理第 " + (reelIndex + 1) + "/" + config.maxReels + " 个 Reels ---");
                processOneReel(function() {
                    randomWait(parseInt(config.minWaitBetweenActions), parseInt(config.maxWaitBetweenActions));
                    reelIndex++;
                    setTimeout(nextReel, 100);
                });
            }

            nextReel();
        });
    }

    nextLoop();
}

/**
 * 启动到 Instagram Reels 页面
 */
function navigateToReels() {
    logd("导航到 Reels 页面...");
    // 打开 Instagram - Android 原生方式
    context.startActivity(context.getPackageManager().getLaunchIntentForPackage("com.instagram.android"));
    randomWait(2000, 3000);

    // 点击底部 Reels 按钮 (通常在第二个位置)
    var w = parseInt(device.getScreenWidth());
    var h = parseInt(device.getScreenHeight());
    click(parseInt(w * 0.3), parseInt(h - 50));
    randomWait(2000, 3000);

    logd("已进入 Reels 页面，开始主循环...");
    mainLoop();
}

/**
 * 从 WPF 获取配置
 */
function getConfigThenStart() {
    logd("正在从 WPF 控制端获取配置...");
    toast("正在获取配置...");
    httpGet(BASE_URL + "/api/config?instance_id=" + encodeURIComponent(INSTANCE_ID), function(data) {
        if (!data) {
            loge("获取配置失败，请检查 WPF 服务是否启动");
            toast("获取配置失败，请检查 WPF 服务");
            exit();
            return;
        }
        config = data;
        logd("✓ 配置获取成功:");
        logd("  targetLang: " + ("" + config.targetLang));
        logd("  maxReels: " + parseInt(config.maxReels));
        logd("  maxFollowsPerReel: " + parseInt(config.maxFollowsPerReel));
        logd("  dailyFollowLimit: " + parseInt(config.dailyFollowLimit));
        toast("配置获取成功: " + ("" + config.targetLang));

        // 获取关键词
        logd("\n正在获取关键词词典...");
        toast("正在获取关键词...");
        httpGet(BASE_URL + "/api/lexicon?lang=" + encodeURIComponent(config.targetLang), function(data) {
            if (!data) {
                loge("获取关键词失败");
                toast("获取关键词失败");
                exit();
                return;
            }
            lexicon = data;
            var kwLen = parseInt(lexicon.keywords.length);
            var swLen = parseInt(lexicon.stopwords.length);
            logd("✓ 关键词获取成功: keywords=" + kwLen + ", stopwords=" + swLen);
            toast("关键词获取成功: " + kwLen + " 个关键词");

            // 初始化
            followedCount = 0;
            isRunning = true;

            // 导航到 Reels
            navigateToReels();
        });
    });
}

/**
 * 上报关注结果
 */
function reportResult(targetId, success, message, callback) {
    var url = BASE_URL + "/api/report/result";
    var bodyObj = {
        instance_id: INSTANCE_ID,
        target_id: targetId,
        success: success,
        message: message,
        timestamp: Date.now()
    };
    httpPost(url, bodyObj, callback);
}

/**
 * 发送心跳
 */
function sendHeartbeat(status, callback) {
    var url = BASE_URL + "/api/report/heartbeat";
    var bodyObj = {
        instance_id: INSTANCE_ID,
        status: status,
        timestamp: Date.now()
    };
    httpPost(url, bodyObj, callback);
}

// ========== 入口 ==========
function main() {
    // 确保能输出日志
    try {
        logd("=====================================");
        logd("Instagram 批量关注脚本 - MVP 版本");
        logd("=====================================");
        toast("脚本启动了...");
    } catch(e) {
        console.log("=====================================");
        console.log("Instagram 批量关注脚本 - MVP 版本");
        console.log("=====================================");
    }

    // 如果不需要卡密验证，直接注释掉这行
    // if (!netcardProcessor()) {
    //     return;
    // }

    // 启动自动化服务
    if (!autoServiceStart(3)) {
        loge("自动化服务启动失败，退出");
        exit();
        return;
    }

    // 开始获取配置
    getConfigThenStart();

    // 保持脚本运行，等待异步回调
    while(isRunning) {
        sleep(1000);
    }

    logd("脚本退出");
}

// ========== 卡密验证 (EasyClick 模板保留) ==========
function netcardProcessor() {
    logd("开始进行卡密验证");
    var appId = "";
    var appSecret = "";
    var cardNo = readConfigString("cardNo");
    if (cardNo == null || cardNo == undefined || ("" + cardNo).length <= 0) {
        toast("请输入卡密");
        loge("请输入卡密");
        exit();
        return false;
    }
    var inited = ecNetCard.netCardInit(appId, appSecret);
    logd("inited card => " + jsonStringify(inited));
    var bind = ecNetCard.netCardBind(cardNo);
    var bindResult = false;
    if (bind != null && bind != undefined && bind["code"] == 0) {
        logd("卡密绑定成功");
        var leftDays = bind['data']['leftDays'] + "天";
        logd("剩余时间：" + leftDays);
        logd("激活时间：" + bind['data']['startTime']);
        logd("过期时间：" + bind['data']['expireTime']);
        bindResult = true;
        toast("卡密剩余时间:" + leftDays);
    } else {
        if (bind == null || bind == undefined) {
            loge("卡密绑定失败,无返回值 ");
            var msg = "卡密绑定失败,无返回值";
            loge(msg);
            toast(msg);
        } else {
            var msg = "卡密绑定失败: " + bind["msg"];
            loge(msg);
            toast(msg);
        }
    }
    return bindResult;
}

function autoServiceStart(time) {
    for (var i = 0; i < time; i++) {
        if (isServiceOk()) {
            return true;
        }
        var started = startEnv();
        logd("第" + (i + 1) + "次启动服务结果: " + started);
        if (isServiceOk()) {
            return true;
        }
    }
    return isServiceOk();
}

main();
