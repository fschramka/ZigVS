using Microsoft.VisualStudio.TestTools.UnitTesting;

// The integration tests start zig and share zig's global cache; run tests one after the other.
[assembly: DoNotParallelize]
