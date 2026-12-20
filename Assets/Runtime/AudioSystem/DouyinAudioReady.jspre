// 抖音的适配器在框架初始化前注入。Unity 在创建音频时也会查询长度，早于 C# 播放请求。
// 在 WebAssembly 绑定导入函数之前检查解码状态，普通 WebGL 保持原样。
(function () {
    if (typeof UnityNamespace === 'undefined' || !UnityNamespace) return;
    var audio = UnityNamespace.UnitySoundAdapter;
    if (!audio || typeof audio._JS_Sound_GetLoadState !== 'function' ||
        typeof audio._JS_Sound_GetLength !== 'function') return;

    var getLength = audio._JS_Sound_GetLength;
    audio._JS_Sound_GetLength = function (id) {
        // 和 Unity WebGL 一致，状态 0 表示已就绪。未就绪时返回 0，不缓存这个结果。
        return audio._JS_Sound_GetLoadState(id) === 0 ? getLength.call(this, id) : 0;
    };
})();
