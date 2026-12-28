using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Volumey.Helper;

namespace Volumey.Tests;

[TestClass]
public class CrashResourcesTests
{
	[TestMethod]
	public void HistoryWrapsInTimeOrderAndIncludesCurrentCounters()
	{
		var resources = new CrashResources();
		for(int i = 0; i < 14; i++)
			resources.Record($"sample-{i:00}");
		var report = resources.Report(new Exception("outer", new OutOfMemoryException()));
		Assert.IsFalse(report.Contains("sample-01"));
		Assert.IsTrue(report.Contains("sample-02"));
		Assert.IsTrue(report.IndexOf("sample-11", StringComparison.Ordinal) < report.IndexOf("sample-12", StringComparison.Ordinal));
		Assert.IsTrue(report.Contains("sample-13"));
		StringAssert.Matches(report, new System.Text.RegularExpressions.Regex(@"Crash \d\d:\d\d:\d\d( \d+){9} -1 -1\]"));
	}

	[TestMethod]
	public void OnlyResourceAndRenderingFailuresIncludeSnapshots()
	{
		var resources = new CrashResources();
		Assert.AreEqual("", resources.Report(new InvalidOperationException()));
		Assert.IsTrue(resources.Report(new COMException("render", unchecked((int)0x88980406))).Contains("Resources ["));
	}
}
