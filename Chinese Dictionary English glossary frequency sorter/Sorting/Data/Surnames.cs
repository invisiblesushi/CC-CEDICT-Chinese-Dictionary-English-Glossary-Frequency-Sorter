namespace Chinese_Dictionary_English_glossary_frequency_sorter.Sorting.Data;

/// <summary>Common Chinese surnames (spec 6.1). Edit freely; characters without a surname line in CC-CEDICT are ignored.</summary>
public static class Surnames
{
    /// <summary>Surnames whose "surname X" meaning comes first (陈 → "surname Chen").</summary>
    public static readonly HashSet<string> Common = Split("""
        王 李 张 刘 陈 杨 黄 赵 吴 周 徐 孙 马 朱 胡 郭 何 高 林 罗 郑 梁 谢 宋 唐 许 韩 冯 邓 曹
        彭 曾 肖 萧 田 董 袁 潘 于 蒋 蔡 余 杜 叶 程 苏 魏 吕 丁 任 沈 姚 卢 姜 崔 钟 谭 陆 汪 范
        金 石 廖 贾 夏 韦 付 方 白 邹 孟 熊 秦 邱 江 尹 薛 闫 段 雷 侯 龙 史 陶 黎 贺 顾 毛 郝 龚
        邵 万 钱 严 覃 武 戴 莫 孔 向 汤 洪 游 简 赖 翁 柯 庄 詹
        """);

    /// <summary>Also everyday words: the everyday meaning stays first and "surname X" comes second (黄 → "yellow", "surname Huang").</summary>
    public static readonly HashSet<string> EverydayFirst = Split("""
        张 黄 高 马 白 金 方 石 田 毛 叶 钱 于 段 夏 江 雷 史 汤 严 谢 万 向 龙 熊 曾 周 姜 钟 付 戴 游
        """);

    private static HashSet<string> Split(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
