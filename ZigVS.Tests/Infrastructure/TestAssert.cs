namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;

    internal static class TestAssert
    {
        /// <summary>Same file system path, ignoring case and separator spelling.</summary>
        internal static void SamePath(string expected, string actual, string? message = null)
        {
            string normalizedExpected = Path.GetFullPath(expected).TrimEnd(Path.DirectorySeparatorChar);
            string normalizedActual = string.IsNullOrWhiteSpace(actual)
                ? "<empty>"
                : Path.GetFullPath(actual).TrimEnd(Path.DirectorySeparatorChar);

            if (!string.Equals(normalizedExpected, normalizedActual, StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail($"Expected path <{normalizedExpected}> but was <{normalizedActual}>. {message}");
            }
        }

        /// <summary>The resolver found <paramref name="expectedPath"/> through the capturer (not the folder name fallback).</summary>
        internal static void ResolvedByCapturer(BuildArtifactResolutionResult result, string expectedPath, RecordingOutput output)
        {
            string details = Describe(result, output);
            Assert.IsTrue(result.Success, "Resolution failed. " + details);
            Assert.AreEqual(ArtifactNameSource.BuildInfoCapturer, result.NameSource, "The exe was not found through the output name capturer. " + details);
            SamePath(expectedPath, result.ArtifactPath, details);
        }

        internal static string Describe(BuildArtifactResolutionResult result, RecordingOutput output)
        {
            return Environment.NewLine +
                   $"Success: {result.Success}, NameSource: {result.NameSource}, ArtifactPath: {result.ArtifactPath}" + Environment.NewLine +
                   $"Message: {result.Message}" + Environment.NewLine +
                   "Attempted: " + string.Join(" | ", result.AttemptedPaths) + Environment.NewLine +
                   "Output window:" + Environment.NewLine + output.Text;
        }

        internal static void Contains(string text, string expectedSubstring, string? message = null)
        {
            if (text.IndexOf(expectedSubstring, StringComparison.OrdinalIgnoreCase) < 0)
            {
                Assert.Fail($"Expected the text to contain <{expectedSubstring}>. {message}{Environment.NewLine}Text:{Environment.NewLine}{text}");
            }
        }

        internal static void DoesNotContain(string text, string unexpectedSubstring, string? message = null)
        {
            if (text.IndexOf(unexpectedSubstring, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Assert.Fail($"Expected the text not to contain <{unexpectedSubstring}>. {message}{Environment.NewLine}Text:{Environment.NewLine}{text}");
            }
        }

        /// <summary>
        /// Waits for work that may hang (a deadlock, an ignored timeout) on a thread pool thread, so a hang
        /// fails the test instead of blocking the test run.
        /// </summary>
        internal static T CompletesWithin<T>(TimeSpan limit, Func<Task<T>> work, string whatHangs)
        {
            Task<T> task = Task.Run(work);
            if (!task.Wait(limit))
            {
                Assert.Fail($"Did not complete within {limit.TotalSeconds:0} s: {whatHangs}");
            }

            return task.GetAwaiter().GetResult();
        }
    }
}
