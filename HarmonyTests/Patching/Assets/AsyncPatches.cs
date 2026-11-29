#if NET452_OR_GREATER || NETCOREAPP
using System;
using System.Threading.Tasks;
using HarmonyLib;
using HarmonyLibTests.Patching;
using TestLibrary;

namespace HarmonyLibTests.Assets
{
		[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncValueResultPatch
	{
		public static void Postfix(int __result)
		{
			AsyncTargets.Events.Add($"postfix:result:{__result}");
		}
	}

		[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncIntReturnPatch
	{
		public static int Postfix(int __result) => __result + 5;
	}

	[HarmonyPatch(typeof(AsyncPatching), nameof(AsyncPatching.ClassicTextAsync))]
	public static class ClassicRefTaskStringPrefix
	{
		public static bool Prefix(ref Task<string> __result)
		{
			__result = Task.FromResult("prefix");
			return false;
		}
	}

#if NETCOREAPP
	[HarmonyPatch(typeof(AsyncPatching), nameof(AsyncPatching.ClassicValueTextAsync))]
	public static class ClassicRefValueTaskStringPrefix
	{
		public static bool Prefix(ref ValueTask<string> __result)
		{
			__result = new ValueTask<string>("prefix");
			return false;
		}
	}
#endif

#if NET11_0_OR_GREATER
	[HarmonyPatch(typeof(InFlightTargets), nameof(InFlightTargets.RunAsync))]
	public static class InFlightPatch
	{
		public static void Postfix(int __result) => InFlightTargets.Events.Add($"postfix:{__result}");
	}

					[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncRefTaskPrefix
	{
		public static bool Prefix(ref Task<int> __result)
		{
			AsyncTargets.Events.Add("prefix:ref");
			__result = Task.FromResult(100);
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncRefTaskUnassignedPrefix
	{
		public static bool Prefix(ref Task<int> __result) => true;
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncRefTaskRunOriginalPrefix
	{
		public static bool Prefix(ref Task<int> __result, ref bool __runOriginal)
		{
			__result = Task.FromResult(100);
			__runOriginal = false;
			return true;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncMixedRunOriginalPrefixes
	{
		[HarmonyPrefix, HarmonyPriority(Priority.First)]
		public static bool Direct(ref int __result)
		{
			__result = 100;
			return false;
		}

		[HarmonyPrefix, HarmonyPriority(Priority.Last)]
		public static bool Channel(ref Task<int> __result, ref bool __runOriginal)
		{
			__result = Task.FromResult(999);
			return true;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.DoAsync))]
	public static class AsyncRefVoidTaskRunOriginalPrefix
	{
		public static bool Prefix(ref Task __result, ref bool __runOriginal)
		{
			__result = Task.Run(() => AsyncTargets.Events.Add("await:void"));
			__runOriginal = false;
			return true;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.DoAsync))]
	public static class AsyncVoidRunOriginalPrefix
	{
		public static void Prefix(ref Task __result, ref bool __runOriginal)
		{
			__result = Task.Run(() => AsyncTargets.Events.Add("await:void"));
			__runOriginal = false;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncRefTaskSkippingUnassignedPrefix
	{
		public static bool Prefix(ref Task<int> __result) => false;
	}

#if NETCOREAPP
	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumValueAsync))]
	public static class AsyncRefValueTaskUnassignedPrefix
	{
		public static bool Prefix(ref ValueTask<int> __result) => true;
	}
#endif

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncDirectIntPrefix
	{
		public static bool Prefix(ref int __result)
		{
			__result = 100;
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync))]
	public static class AsyncRefTaskRunPrefix
	{
		public static bool Prefix(ref Task<int> __result)
		{
			__result = Task.FromException<int>(new Exception("the assigned task must not be awaited"));
			return true;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumValueAsync))]
	public static class AsyncRefValueTaskPrefix
	{
		public static bool Prefix(ref ValueTask<int> __result)
		{
			__result = new ValueTask<int>(200);
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.DoAsync))]
	public static class AsyncRefVoidTaskPrefix
	{
		public static bool Prefix(ref Task __result)
		{
			AsyncTargets.Events.Add("prefix:ref");
			__result = Task.CompletedTask;
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.TryCheckAsync))]
	public static class AsyncRefBoolTaskPrefix
	{
		public static bool Prefix(ref Task<bool> __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:ref");
			__result = Task.FromResult(true);
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.TryCheckAsync))]
	public static class AsyncBoolControlPrefix
	{
		public static async Task<bool> Prefix()
		{
			AsyncPrefixTargets.Events.Add("prefix:start");
			await Task.Yield();
			AsyncPrefixTargets.Events.Add("prefix:end");
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.BoxAsync))]
	public static class AsyncRefBoxedTaskPrefix	{
		public static bool Prefix(ref Task<int> __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:ref");
			__result = Task.FromResult(7);
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.FormatAsync))]
	public static class AsyncRefBoxedInterfaceTaskPrefix
	{
		public static bool Prefix(ref Task<int> __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:ref");
			__result = Task.FromResult(9);
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.TextAsync))]
	public static class AsyncRefTextTaskPrefix
	{
		public static bool Prefix(ref Task<string> __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:ref");
			__result = Task.FromResult("prefix");
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.TextAsync))]
	public static class AsyncRefTextResultPrefix
	{
		public static bool Prefix(ref string __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:direct");
			__result = "prefix";
			return false;
		}
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.ValueTextAsync))]
	public static class AsyncRefValueTaskStringPrefix
	{
		public static bool Prefix(ref ValueTask<string> __result)
		{
			AsyncPrefixTargets.Events.Add("prefix:valuetasktext");
			__result = new ValueTask<string>(Task.Run(async () =>
			{
				AsyncPrefixTargets.Events.Add("await:valuetasktext");
				await Task.Yield();
				return "prefix";
			}));
			return false;
		}
	}

	public static class AsyncRefTaskStringPrefix
	{
		public static bool Prefix(ref Task<string> __result)
		{
			__result = Task.FromResult("wrong");
			return false;
		}
	}

	public static class AsyncRefTaskPostfix
	{
		public static void Postfix(ref Task<int> __result) { }
	}

	[HarmonyPatch(typeof(AsyncPrefixTargets), nameof(AsyncPrefixTargets.DoRejectAsync))]
	public static class AsyncInvalidResultPrefixPatch
	{
		public static async Task<int> Prefix()
		{
			await Task.Yield();
			return 1;
		}
	}
#endif

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.RefSumAsync))]
	public static class AsyncRefValueResultPatch
	{
		public static void Postfix(ref int __result)
		{
			AsyncTargets.Events.Add($"postfix:before:{__result}");
			__result += 1;
		}
	}

		[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.RefSumAsync))]
	public static class AsyncRefTaskOfTResultPatch
	{
		public static void Postfix(ref Task<int> __result)
		{
			AsyncTargets.Events.Add($"postfix:result:{__result.Result}");
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.DoRefAsync))]
	public static class AsyncRefTaskResultPatch
	{
		public static void Postfix(ref Task __result)
		{
			AsyncTargets.Events.Add($"postfix:completed:{__result.IsCompleted}");
		}
	}

	[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.SumAsync), MethodType.Async)]
	public static class AsyncMethodTypePatch
	{
		public static void Postfix() { }
	}

#if NETCOREAPP
			[HarmonyPatch(typeof(AsyncTargets), nameof(AsyncTargets.RefSumValueAsync))]
	public static class AsyncRefValueTaskOfTResultPatch
	{
		public static void Postfix(ref ValueTask<int> __result)
		{
			AsyncTargets.Events.Add($"postfix:result:{__result.Result}");
		}
	}
#endif
}
#endif
