using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib.Internal.Patching;
using HarmonyLib.Internal.RuntimeFixes;
using HarmonyLib.Internal.Util;
using HarmonyLib.Public.Patching;
using HarmonyLib.Tools;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using System.Text;
using MethodBody = Mono.Cecil.Cil.MethodBody;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace HarmonyLib
{
	/// <summary>Patch function helpers</summary>
	internal static class PatchFunctions
	{
		/// <summary>Refuses runtime-async patch signatures that cannot exchange a result</summary>
		/// <param name="original">Method to be patched</param>
		/// <param name="prefix">Prefix patch</param>
		/// <param name="postfix">Postfix patch</param>
		/// <param name="finalizer">Finalizer patch</param>
		///
		internal static void ValidateRuntimeAsyncPatchSet(MethodBase original, HarmonyMethod prefix, HarmonyMethod postfix, HarmonyMethod finalizer)
			=> ValidateRuntimeAsyncPatchSet(original, AsPatchMethods(prefix), AsPatchMethods(postfix), AsPatchMethods(finalizer));

		/// <summary>Refuses runtime-async patch signatures that cannot exchange a result</summary>
		/// <param name="original">Method to be patched</param>
		/// <param name="prefixes">Prefix patches</param>
		/// <param name="postfixes">Postfix patches</param>
		/// <param name="finalizers">Finalizer patches</param>
		/// <param name="includeRegisteredPrefixes">Also compare against prefixes already registered on the original</param>
		///
		internal static void ValidateRuntimeAsyncPatchSet(MethodBase original, IEnumerable<MethodInfo> prefixes, IEnumerable<MethodInfo> postfixes, IEnumerable<MethodInfo> finalizers, bool includeRegisteredPrefixes = true)
		{
			if (!AccessTools.IsRuntimeAsync(original)) return;

			var newPrefixes = AsMethodArray(prefixes);
			var newPostfixes = AsMethodArray(postfixes);
			var newFinalizers = AsMethodArray(finalizers);

			foreach (var prefix in newPrefixes)
			{
				ValidateRuntimeAsyncPrefixReturnType(original, prefix);
				ValidateAwaitableResultParameters(original, prefix, HarmonyPatchType.Prefix);
			}

			var prefixesToCheck = includeRegisteredPrefixes
				? GetRegisteredPrefixes(original).Concat(newPrefixes)
				: newPrefixes;
			RequireConsistentPrefixResultChannel(original, prefixesToCheck);

			foreach (var postfix in newPostfixes)
				ValidateAwaitableResultParameters(original, postfix, HarmonyPatchType.Postfix);
			foreach (var finalizer in newFinalizers)
				ValidateAwaitableResultParameters(original, finalizer, HarmonyPatchType.Finalizer);
		}

		static IEnumerable<MethodInfo> AsPatchMethods(HarmonyMethod patch)
			=> patch?.method is null ? Enumerable.Empty<MethodInfo>() : new[] { patch.method };

		static MethodInfo[] AsMethodArray(IEnumerable<MethodInfo> methods)
			=> methods is null ? new MethodInfo[0] : methods.Where(method => method is not null).ToArray();

		static IEnumerable<MethodInfo> GetRegisteredPrefixes(MethodBase original)
			=> (original.GetPatchInfo()?.prefixes.Select(patch => patch.PatchMethod) ?? Enumerable.Empty<MethodInfo>())
				.Where(prefix => prefix is not null);

		/// <summary>Rejects prefixes that use different awaitable __result channel types</summary>
		/// <param name="original">Method to be patched</param>
		/// <param name="prefixes">Prefix patches to inspect</param>
		///
		static void RequireConsistentPrefixResultChannel(MethodBase original, IEnumerable<MethodInfo> prefixes)
		{
			Type channelType = null;
			MethodInfo channelPatch = null;

			foreach (var prefix in prefixes)
			{
				foreach (var result in GetAwaitableResultParameters(prefix))
				{
					if (channelType is not null && channelType != result.awaitableType)
						throw new InvalidHarmonyPatchArgumentException(
							$"Prefix {prefix.FullDescription()} declares {result.awaitableType.FullName} __result, but prefix {channelPatch.FullDescription()} declares {channelType.FullName} __result",
							original, prefix);

					channelType = result.awaitableType;
					channelPatch = prefix;
				}
			}
		}

		static void ValidateAwaitableResultParameters(MethodBase original, MethodInfo method, HarmonyPatchType role)
		{
			var returnType = AccessTools.GetIlReturnType(original);
			foreach (var result in GetAwaitableResultParameters(method))
			{
				if (role == HarmonyPatchType.Prefix)
				{
					if (!result.parameter.ParameterType.IsByRef)
						throw new InvalidHarmonyPatchArgumentException(
							$"Prefix patch {method.FullDescription()} declares __result as {result.awaitableType.FullName}; declare it as ref {result.awaitableType.FullName} __result",
							original, method);
					if (returnType == typeof(void))
					{
						if (result.awaitedValueType is not null)
							throw new InvalidHarmonyPatchArgumentException(
								$"{original.FullDescription()} returns void; remove the __result parameter from prefix {method.FullDescription()}",
								original, method);
						continue;
					}
					if (result.awaitedValueType is null || !returnType.IsAssignableFrom(result.awaitedValueType))
						throw new InvalidHarmonyPatchArgumentException(
							$"Cannot assign {result.awaitableType.FullName} to __result of {original.FullDescription()}; declare ref Task<{returnType.FullName}> __result",
							original, method);
					continue;
				}

				if (role == HarmonyPatchType.Postfix)
				{
					if (result.parameter.ParameterType.IsByRef)
						throw new InvalidHarmonyPatchArgumentException(
							$"Runtime-async methods do not materialize their {result.awaitableType.FullName}; declare __result as {result.awaitableType.FullName} (without ref)",
							original, method);
					if (returnType == typeof(void))
					{
						if (result.awaitedValueType is not null)
							throw new InvalidHarmonyPatchArgumentException(
								$"{original.FullDescription()} returns void; remove the __result parameter from postfix {method.FullDescription()}",
								original, method);
						continue;
					}
					if (result.awaitedValueType is null || !result.awaitedValueType.IsAssignableFrom(returnType))
						throw new InvalidHarmonyPatchArgumentException(
							$"Cannot read {returnType.FullName} as {result.awaitableType.FullName} in postfix {method.FullDescription()}; declare __result as Task<{returnType.FullName}>",
							original, method);
					continue;
				}

				throw new InvalidHarmonyPatchArgumentException(
					returnType == typeof(void)
						? $"Runtime-async methods do not materialize their {result.awaitableType.FullName}; remove the __result parameter"
						: $"Runtime-async methods do not materialize their {result.awaitableType.FullName}; declare __result as {returnType.FullName}",
					original, method);
			}
		}

		static IEnumerable<(ParameterInfo parameter, Type awaitableType, Type awaitedValueType)> GetAwaitableResultParameters(MethodInfo method)
		{
			foreach (var (parameter, realName) in method.GetParametersWithRealNames())
			{
				if (realName != "__result") continue;

				var awaitableType = parameter.ParameterType.IsByRef
					? parameter.ParameterType.GetElementType()
					: parameter.ParameterType;
				if (AccessTools.GetAwaitableType(awaitableType, out var awaitedValueType) == AccessTools.AwaitableType.None) continue;

				yield return (parameter, awaitableType, awaitedValueType);
			}
		}

		static void ValidateRuntimeAsyncPrefixReturnType(MethodBase original, MethodInfo method)
		{
			if (AccessTools.GetAwaitableType(method.ReturnType, out var awaitedType) == AccessTools.AwaitableType.None) return;
			if (awaitedType is null || awaitedType == typeof(bool)) return;

			var returnType = AccessTools.GetIlReturnType(original);
			if (AccessTools.TryGetCombinedPrefixResult(awaitedType, returnType, out _)) return;

			var remedy = returnType == typeof(void)
				? "return `Task` or `Task<bool>`"
				: $"return `Task`, `Task<bool>`, `Task<(bool, {returnType.FullName})>` or declare `ref Task<{returnType.FullName}> __result`";
			throw new InvalidHarmonyPatchArgumentException(
				$"Prefix patch {method.FullDescription()} returns {method.ReturnType.FullName}, but {original.FullDescription()} returns {returnType.FullName}; {remedy}",
				original, method);
		}

		/// <summary>Sorts patch methods by their priority rules</summary>
		/// <param name="original">The original method</param>
		/// <param name="patches">Patches to sort</param>
		/// <param name="debug">Use debug mode</param>
		/// <returns>The sorted patch methods</returns>
		///
		internal static List<MethodInfo> GetSortedPatchMethods(MethodBase original, Patch[] patches, bool debug) => new PatchSorter(patches, debug).Sort(original);

		/// <summary>Sorts patch methods by their priority rules</summary>
		/// <param name="original">The original method</param>
		/// <param name="patches">Patches to sort</param>
		/// <param name="debug">Use debug mode</param>
		/// <returns>The sorted patch methods</returns>
		///
		internal static Patch[] GetSortedPatchMethodsAsPatches(MethodBase original, Patch[] patches, bool debug) => new PatchSorter(patches, debug).SortAsPatches(original);

		/// <summary>Creates new replacement method with the latest patches and detours the original method</summary>
		/// <param name="original">The original method</param>
		/// <param name="patchInfo">Information describing the patches</param>
		/// <returns>The newly created replacement method</returns>
		///
		internal static MethodInfo UpdateWrapper(MethodBase original, PatchInfo patchInfo)
		{
			var patcher = original.GetMethodPatcher();
			var dmd = patcher.PrepareOriginal();

			if (dmd != null)
			{
				var ctx = new ILContext(dmd.Definition);
				HarmonyManipulator.Manipulate(original, patchInfo, ctx);
			}

			try
			{
				return patcher.DetourTo(dmd?.Generate()) as MethodInfo;
			}
			catch (Exception ex)
			{
				throw HarmonyException.Create(ex, dmd?.Definition?.Body);
			}
		}

		internal static MethodInfo ReversePatch(HarmonyMethod standin, MethodBase original, MethodInfo postTranspiler, MethodInfo postManipulator)
		{
			if (standin is null)
				throw new ArgumentNullException(nameof(standin));
			if (standin.method is null)
				throw new ArgumentNullException(nameof(standin), $"{nameof(standin)}.{nameof(standin.method)} is NULL");
			if (!standin.method.IsStatic)
				throw new ArgumentException(nameof(standin), $"{nameof(standin)}.{nameof(standin.method)} is not static");

			var debug = standin.debug ?? false;
			var transpilers = new List<MethodInfo>();
			var ilmanipulators = new List<MethodInfo>();
			if (standin.reversePatchType == HarmonyReversePatchType.Snapshot)
			{
				var info = Harmony.GetPatchInfo(original);
				transpilers.AddRange(GetSortedPatchMethods(original, info.Transpilers.ToArray(), debug));
				ilmanipulators.AddRange(GetSortedPatchMethods(original, info.ILManipulators.ToArray(), debug));
			}
			if (postTranspiler is object) transpilers.Add(postTranspiler);
			if (postManipulator is object) ilmanipulators.Add(postManipulator);

			Logger.Log(Logger.LogChannel.Info, () =>
			{
				var sb = new StringBuilder();
				sb.AppendLine($"Reverse patching {standin.method.FullDescription()} with {original.FullDescription()}");
				static void PrintInfo(StringBuilder sb, ICollection<MethodInfo> methods, string name)
				{
					if (methods.Count <= 0) return;
					sb.AppendLine($"{name}:");
					foreach (var method in methods)
						sb.AppendLine($"  * {method.FullDescription()}");
				}
				PrintInfo(sb, transpilers, "Transpiler");
				PrintInfo(sb, ilmanipulators, "Manipulators");
				return sb.ToString();
			}, debug);

			MethodBody patchBody = null;
#pragma warning disable CA2000 // pinned with PatchTools.RememberObject later
			var hook = new ILHook(
#pragma warning restore CA2000
				standin.method, ctx =>
			{
				if (!(original is MethodInfo mi))
					return;

				patchBody = ctx.Body;

				var patcher = mi.GetMethodPatcher();
				var dmd = patcher.CopyOriginal();

				if (dmd == null)
					throw new NullReferenceException($"Cannot reverse patch {mi.FullDescription()}: method patcher ({patcher.GetType().FullDescription()}) can't copy original method body");

				var manipulator = new ILManipulator(dmd.Definition.Body, debug);

				// Copy over variables from the original code
				ctx.Body.Variables.Clear();
				foreach (var variableDefinition in manipulator.Body.Variables)
					ctx.Body.Variables.Add(new VariableDefinition(ctx.Module.ImportReference(variableDefinition.VariableType)));

				foreach (var methodInfo in transpilers)
					manipulator.AddTranspiler(methodInfo);

				manipulator.WriteTo(ctx.Body, standin.method);

				HarmonyManipulator.ApplyManipulators(ctx, original, ilmanipulators, null);

				StackTraceFixes.FixStackTrace(ctx);

				// Normalize rets in case they get removed
				Instruction retIns = null;
				foreach (var instruction in ctx.Instrs.Where(i => i.OpCode == OpCodes.Ret))
				{
					retIns ??= ctx.IL.Create(OpCodes.Ret);
					instruction.OpCode = OpCodes.Br;
					instruction.Operand = retIns;
				}
				if (retIns != null)
					ctx.IL.Append(retIns);

				// TODO: Handle new debugType
				Logger.Log(Logger.LogChannel.IL,
					() => $"Generated reverse patcher ({ctx.Method.FullName}):\n{ctx.Body.ToILDasmString()}", debug);
			}, applyByDefault: false);

			try
			{
				hook.Apply();
			}
			catch (Exception ex)
			{
				throw HarmonyException.Create(ex, patchBody);
			}

			var replacement = hook.Method as MethodInfo;
			PatchTools.RememberObject(standin.method, (replacement, hook));
			return replacement;
		}

		internal static IEnumerable<CodeInstruction> ApplyTranspilers(MethodBase methodBase, ILGenerator generator, int maxTranspilers = 0)
		{
			var patcher = methodBase.GetMethodPatcher();
			var dmd = patcher.CopyOriginal();

			if (dmd == null)
				throw new NullReferenceException($"Cannot reverse patch {methodBase.FullDescription()}: method patcher ({patcher.GetType().FullDescription()}) can't copy original method body");

			var manipulator = new ILManipulator(dmd.Definition.Body, false);

			var info = methodBase.GetPatchInfo();
			if (info is object)
			{
				var sortedTranspilers = GetSortedPatchMethods(methodBase, info.transpilers, false);
				for (var i = 0; i < maxTranspilers && i < sortedTranspilers.Count; i++)
					manipulator.AddTranspiler(sortedTranspilers[i]);
			}

			return manipulator.GetInstructions(generator, methodBase);
		}

		internal static void UnpatchConditional(Func<Patch, bool> executionCondition)
		{
			var originals = PatchProcessor.GetAllPatchedMethods().ToList(); // keep as is to avoid "Collection was modified"
			foreach (var original in originals)
			{
				var info = PatchProcessor.GetPatchInfo(original);
				var patchProcessor = new PatchProcessor(null, original);

				info.Postfixes.DoIf(executionCondition, patchInfo => patchProcessor.Unpatch(patchInfo.PatchMethod));
				info.Prefixes.DoIf(executionCondition, patchInfo => patchProcessor.Unpatch(patchInfo.PatchMethod));
				info.ILManipulators.DoIf(executionCondition, patchInfo => patchProcessor.Unpatch(patchInfo.PatchMethod));
				info.Transpilers.DoIf(executionCondition, patchInfo => patchProcessor.Unpatch(patchInfo.PatchMethod));
				info.Finalizers.DoIf(executionCondition, patchInfo => patchProcessor.Unpatch(patchInfo.PatchMethod));
			}
		}
	}
}
