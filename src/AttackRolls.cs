using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Harmony;
using UnityEngine;
using Random = UnityEngine.Random;

namespace CupheadCoop
{
    public partial class CoopSyncController
    {
        private static readonly HashSet<Type> patchedEncounters = new HashSet<Type>();
        private readonly Dictionary<int,int> rollsBySite = new Dictionary<int,int>();
        private int rollAttempt;
        private static readonly Dictionary<MethodInfo,MethodInfo> randomCalls = MakeRandomCalls();
        private static readonly OpCode[] singleByte = new OpCode[256], doubleByte = new OpCode[256];

        private static Dictionary<MethodInfo,MethodInfo> MakeRandomCalls()
        {
            var result = new Dictionary<MethodInfo,MethodInfo>();
            AddRoll(result,typeof(Random),"Range",new Type[]{typeof(int),typeof(int)},"RollInt");
            AddRoll(result,typeof(Random),"Range",new Type[]{typeof(float),typeof(float)},"RollFloat");
            AddRoll(result,typeof(Random),"get_value",Type.EmptyTypes,"RollUnit");
            AddRoll(result,typeof(Rand),"Bool",Type.EmptyTypes,"RollBool");
            AddRoll(result,typeof(MinMax),"RandomFloat",Type.EmptyTypes,"RollMinMaxFloat");
            AddRoll(result,typeof(MinMax),"RandomInt",Type.EmptyTypes,"RollMinMaxInt");
            return result;
        }

        private static void AddRoll(Dictionary<MethodInfo,MethodInfo> table,Type t,string name,Type[] args,string wrapper)
        {
            table.Add(t.GetMethod(name,args),typeof(CoopSyncController).GetMethod(wrapper,BindingFlags.Public|BindingFlags.Static));
        }

        private struct ScopedAttackRoll : IDisposable
        {
            private bool active;
            private Random.State saved;
            internal ScopedAttackRoll(int site)
            {
                var sync = rootController;
                saved = default(Random.State);
                active = sync != null && sync._transport.IsConnected && Level.Current != null && sync._rootAttempt != 0;
                if (!active) return;
                if (sync.rollAttempt != sync._rootAttempt)
                {
                    sync.rollAttempt = sync._rootAttempt;
                    sync.rollsBySite.Clear();
                }
                int count;
                sync.rollsBySite.TryGetValue(site,out count);
                sync.rollsBySite[site] = count + 1;
                saved = Random.state;
                Random.InitState(unchecked(sync.rollAttempt ^ (site * 486187739) ^ (count * 16777619)));
            }
            public void Dispose() { if (active) Random.state = saved; }
        }

        public static int RollInt(int a,int b,int site) { using(new ScopedAttackRoll(site)) return Random.Range(a,b); }
        public static float RollFloat(float a,float b,int site) { using(new ScopedAttackRoll(site)) return Random.Range(a,b); }
        public static float RollUnit(int site) { using(new ScopedAttackRoll(site)) return Random.value; }
        public static bool RollBool(int site) { using(new ScopedAttackRoll(site)) return Rand.Bool(); }
        public static float RollMinMaxFloat(MinMax range,int site) { using(new ScopedAttackRoll(site)) return range.RandomFloat(); }
        public static int RollMinMaxInt(MinMax range,int site) { using(new ScopedAttackRoll(site)) return range.RandomInt(); }

        // Filter by call operands before asking Harmony to rewrite a method.
        private static bool ContainsAttackRoll(MethodInfo method)
        {
            var body = method.GetMethodBody();
            if (body == null || method.ContainsGenericParameters) return false;
            byte[] code = body.GetILAsByteArray();
            for (int at=0; at<code.Length;)
            {
                int first=code[at++];
                OpCode op=first==254 ? doubleByte[code[at++]] : singleByte[first];
                switch(op.OperandType)
                {
                    case OperandType.InlineMethod:
                        if (op==OpCodes.Call || op==OpCodes.Callvirt)
                        {
                            var target=method.Module.ResolveMethod(BitConverter.ToInt32(code,at),
                                method.DeclaringType.GetGenericArguments(),method.GetGenericArguments()) as MethodInfo;
                            if (target!=null && randomCalls.ContainsKey(target)) return true;
                        }
                        at+=4; break;
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineI: case OperandType.ShortInlineVar: case OperandType.ShortInlineBrTarget: at++; break;
                    case OperandType.InlineVar: at+=2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: at+=8; break;
                    case OperandType.InlineSwitch: at+=4+4*BitConverter.ToInt32(code,at); break;
                    default: at+=4; break;
                }
            }
            return false;
        }

        private static void InstallBossRolls(Type encounter)
        {
            if (!patchedEncounters.Add(encounter)) return;
            foreach(var field in typeof(OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public))
            {
                OpCode op=(OpCode)field.GetValue(null);
                (op.Size==1 ? singleByte : doubleByte)[op.Value & 255]=op;
            }
            var patcher=HarmonyInstance.Create("duet.attack-rolls");
            var rewrite=new HarmonyMethod(typeof(CoopSyncController),"RewriteAttackRolls");
            int count=0;
            foreach(Type type in encounter.Assembly.GetTypes())
            {
                if (!type.FullName.StartsWith(encounter.FullName,StringComparison.Ordinal) || type.ContainsGenericParameters) continue;
                foreach(MethodInfo method in type.GetMethods(AllFlags|BindingFlags.DeclaredOnly))
                {
                    try {
                        if (!ContainsAttackRoll(method)) continue;
                        patcher.Patch(method,null,null,rewrite);
                        count++;
                    } catch(Exception ex) {
                        CupheadCoopBootstrapper.Log("Attack RNG skipped " + type.Name + "." + method.Name + ": " + ex.Message);
                    }
                }
            }
            CupheadCoopBootstrapper.Log("Attack RNG: " + encounter.Name + ", methods=" + count);
        }

        private static IEnumerable<CodeInstruction> RewriteAttackRolls(MethodBase original, IEnumerable<CodeInstruction> instructions)
        {
            int index=0;
            foreach(var instruction in instructions)
            {
                MethodInfo fn=instruction.operand as MethodInfo, wrapper;
                if ((instruction.opcode==OpCodes.Call || instruction.opcode==OpCodes.Callvirt) &&
                    fn!=null && randomCalls.TryGetValue(fn,out wrapper))
                {
                    var key=new CodeInstruction(OpCodes.Ldc_I4,unchecked(original.MetadataToken*397 + index));
                    key.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return key;
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=wrapper;
                }
                yield return instruction;
                index++;
            }
        }
    }
}
