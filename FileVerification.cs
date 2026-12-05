using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

static class FileVerification
{
    public static string Inspect(string path, string reference, Func<string,string> signature)
    {
        string expected = reference.Trim();
        var entry = Regex.Match(expected, @"\A([0-9a-fA-F]{64}) [ *](.+)\z");
        if (entry.Success)
        {
            if (!string.Equals(Path.GetFileName(entry.Groups[2].Value), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("校验行中的文件名与所选文件不一致。");
            expected = entry.Groups[1].Value;
        }
        if (expected.Length != 0 && !Regex.IsMatch(expected, @"\A[0-9a-fA-F]{64}\z"))
            throw new ArgumentException("参考 SHA-256 应为 64 个十六进制字符。");
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var hash = SHA256.Create())
        {
            string actual = BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "");
            string verdict = expected.Length == 0 ? "未提供参考值" :
                actual.Equals(expected, StringComparison.OrdinalIgnoreCase) ? "哈希一致" : "哈希不一致";
            return verdict + Environment.NewLine + "文件  " + path + Environment.NewLine
                + "实际 SHA-256  " + actual + Environment.NewLine
                + (expected.Length == 0 ? "" : "参考 SHA-256  " + expected + Environment.NewLine)
                + Environment.NewLine + signature(path);
        }
    }
}
