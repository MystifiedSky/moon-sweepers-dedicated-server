using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MoonDedicated
{
    // Opt-in diagnostics (MOON_TRACE_CREW=1): log the host's crew decisions that game 1.1
    // added (capsules, deposits, custody, intake). Every hook calls the original and only
    // records arguments and results; nothing is changed. A hook that cannot be installed
    // is reported and skipped, so tracing can never block startup.
    internal static unsafe class CrewTrace
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ApplyCanister(IntPtr self, int op, IntPtr c, IntPtr carrier, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void CanisterDenied(IntPtr self, int id, IntPtr holder, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Refusal(IntPtr self, IntPtr player, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte PlayerIdVec(IntPtr self, IntPtr player, int id, IntPtr v, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte PlayerIdVec2(IntPtr self, IntPtr player, int id, IntPtr a, IntPtr b, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double KgPlayerId(IntPtr self, IntPtr player, int id, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double KgPlayerIdVec(IntPtr self, IntPtr player, int id, IntPtr v, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double KgPlayerIdVec2(IntPtr self, IntPtr player, int id, IntPtr a, IntPtr b, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double KgPlayerKg(IntPtr self, IntPtr player, double kg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double Deliver(IntPtr self, IntPtr player, int id, double capacity, IntPtr reason, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double VehicleDust(IntPtr self, IntPtr id, IntPtr player, double capacity, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Deny(IntPtr self, ulong crewmate, int id, IntPtr holder, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Intake(IntPtr self, int kind, ulong sender, IntPtr reader, byte host, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Custody(IntPtr self, ulong sender, IntPtr player, IntPtr reader, byte host, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Decide(IntPtr self, byte accepted, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte BeginFlight(IntPtr self, IntPtr player, int id, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Carrier(IntPtr self, int id, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Flight(IntPtr self, IntPtr reader, IntPtr player, byte host, IntPtr mi);
        // late-game systems that reference the local player in 1.1.1 (vehicles, belts, research, launch, creative)
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr BringOutD(IntPtr self, IntPtr view, int vehicle, IntPtr storage, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Int3Msg(IntPtr self, int a, int b, int c, IntPtr msg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Int2Msg(IntPtr self, int a, int b, IntPtr msg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ObjOutOut(IntPtr self, IntPtr a, IntPtr outA, IntPtr outB, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Dismantle(IntPtr self, IntPtr belt, IntPtr player, IntPtr poured, IntPtr left, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void ObjObj(IntPtr self, IntPtr a, IntPtr b, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ObjMsgInt(IntPtr self, IntPtr a, IntPtr msg, int lab, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Int2ObjMsg(IntPtr self, int a, int b, IntPtr view, IntPtr msg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ObjObjMsg(IntPtr self, IntPtr a, IntPtr b, IntPtr msg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ObjMsg(IntPtr self, IntPtr a, IntPtr msg, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte ObjIntInt(IntPtr self, IntPtr a, int b, int c, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr TakeD(IntPtr self, IntPtr taker, IntPtr handover, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte BuildBelt(IntPtr self, IntPtr builder, IntPtr plan, IntPtr reason, IntPtr id, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Launch(IntPtr self, double capacity, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte LaunchWorth(IntPtr self, double capacity, IntPtr worth, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte Upgrade(IntPtr self, IntPtr builder, int id, int mark, IntPtr reason, IntPtr mi);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte UpgradeLine(IntPtr self, IntPtr builder, int id, int mark, IntPtr reason, IntPtr count, IntPtr mi);

        static readonly List<Delegate> keep = new List<Delegate>();
        static int upserts;
        static readonly Dictionary<string, long> lastLog = new Dictionary<string, long>();
        static bool Due(string key, long ms = 500)
        {
            long now = Environment.TickCount64;
            if (lastLog.TryGetValue(key, out var t) && now - t < ms) return false;
            lastLog[key] = now; return true;
        }
        static int CanId(IntPtr c) => c == IntPtr.Zero ? 0 : *(int*)c;   // MoonDroppedCanister is a struct passed by reference; id at 0x0

        static string S(IntPtr s) { try { return s == IntPtr.Zero ? "null" : Il2.ReadString(s); } catch { return "?"; } }
        static string V(IntPtr v) => v == IntPtr.Zero ? "null" : $"({((float*)v)[0]:0.0},{((float*)v)[1]:0.0},{((float*)v)[2]:0.0})";
        static void T(string m) => Log.Info("[trace] " + m);
        static string O(IntPtr outString) => outString == IntPtr.Zero ? "-" : S(*(IntPtr*)outString);

        static void Try(string what, Func<Delegate> install)
        {
            try { keep.Add(install()); }
            catch (Exception e) { Log.Warn("[trace] hook " + what + " skipped: " + e.Message); }
        }

        public static void Install()
        {
            if (Environment.GetEnvironmentVariable("MOON_TRACE_CREW") != "1") return;
            var w = Game.KWorld; var c = Game.KCrew;

            ApplyCanister oApply = null;
            Try("ApplyCrewCanister", () => oApply = Hooks.Method(w, "ApplyCrewCanister", 3, (ApplyCanister)((self, op, can, carrier, mi) => {
                byte r = oApply(self, op, can, carrier, mi);
                upserts += (op & 0xFF) == 1 ? 1 : 0;
                if ((op & 0xFF) != 1 || r == 0 || Due("upsert" + CanId(can), 250))
                    T($"ApplyCrewCanister op={op & 0xFF} id={CanId(can)} carrier={S(carrier)} -> {r} (upserts={upserts})");
                return r;
            })));
            CanisterDenied oDenied = null;
            Try("ApplyCrewCanisterDenied", () => oDenied = Hooks.Method(w, "ApplyCrewCanisterDenied", 2, (CanisterDenied)((self, id, holder, mi) => {
                T($"ApplyCrewCanisterDenied id={id} holder={S(holder)}"); oDenied(self, id, holder, mi);
            })));
            Refusal oRefusal = null;
            Try("CapsuleRefusal", () => oRefusal = Hooks.Method(w, "CapsuleRefusal", 1, (Refusal)((self, player, mi) => {
                var r = oRefusal(self, player, mi); T($"CapsuleRefusal player={S(player)} -> {S(r)}"); return r;
            })));
            PlayerIdVec oCarry = null;
            Try("CarryDustCanister", () => oCarry = Hooks.Method(w, "CarryDustCanister", 3, (PlayerIdVec)((self, p, id, v, mi) => {
                var r = oCarry(self, p, id, v, mi); T($"CarryDustCanister player={S(p)} id={id} at={V(v)} -> {r}"); return r;
            })));
            PlayerIdVec2 oCatch = null;
            Try("CatchFlyingCanister", () => oCatch = Hooks.Method(w, "CatchFlyingCanister", 4, (PlayerIdVec2)((self, p, id, a, b, mi) => {
                var r = oCatch(self, p, id, a, b, mi); T($"CatchFlyingCanister player={S(p)} id={id} -> {r}"); return r;
            })));
            KgPlayerId oCollectCarried = null;
            Try("CollectCarriedCanister", () => oCollectCarried = Hooks.Method(w, "CollectCarriedCanister", 2, (KgPlayerId)((self, p, id, mi) => {
                var r = oCollectCarried(self, p, id, mi); T($"CollectCarriedCanister player={S(p)} id={id} -> {r:0.###} kg"); return r;
            })));
            KgPlayerIdVec oCollectDust = null;
            Try("CollectDustCanister", () => oCollectDust = Hooks.Method(w, "CollectDustCanister", 3, (KgPlayerIdVec)((self, p, id, v, mi) => {
                var r = oCollectDust(self, p, id, v, mi); T($"CollectDustCanister player={S(p)} id={id} at={V(v)} -> {r:0.###} kg"); return r;
            })));
            KgPlayerIdVec2 oCollectFlying = null;
            Try("CollectFlyingCanister", () => oCollectFlying = Hooks.Method(w, "CollectFlyingCanister", 4, (KgPlayerIdVec2)((self, p, id, a, b, mi) => {
                var r = oCollectFlying(self, p, id, a, b, mi); T($"CollectFlyingCanister player={S(p)} id={id} -> {r:0.###} kg"); return r;
            })));
            KgPlayerKg oCrewDeposit = null;
            Try("CrewDeposit", () => oCrewDeposit = Hooks.Method(w, "CrewDeposit", 2, (KgPlayerKg)((self, p, kg, mi) => {
                var r = oCrewDeposit(self, p, kg, mi); T($"CrewDeposit player={S(p)} kg={kg:0.###} -> {r:0.###}"); return r;
            })));
            Deliver oDeliver = null;
            Try("DeliverCarriedCapsule", () => oDeliver = Hooks.Method(w, "DeliverCarriedCapsule", 4, (Deliver)((self, p, id, cap, reason, mi) => {
                var r = oDeliver(self, p, id, cap, reason, mi);
                T($"DeliverCarriedCapsule player={S(p)} id={id} capacity={cap:0.###} -> {r:0.###} reason={(reason == IntPtr.Zero ? "-" : S(*(IntPtr*)reason))}");
                return r;
            })));
            VehicleDust oVehicle = null;
            Try("DepositVehicleDust", () => oVehicle = Hooks.Method(w, "DepositVehicleDust", 3, (VehicleDust)((self, id, p, cap, mi) => {
                var r = oVehicle(self, id, p, cap, mi); T($"DepositVehicleDust storage={S(id)} player={S(p)} capacity={cap:0.###} -> {r:0.###}"); return r;
            })));

            Deny oDeny = null;
            Try("DenyCanister", () => oDeny = Hooks.Method(c, "DenyCanister", 3, (Deny)((self, mate, id, holder, mi) => {
                T($"DenyCanister crewmate={mate} id={id} holder={S(holder)}"); oDeny(self, mate, id, holder, mi);
            })));
            Intake oIntake = null;
            Try("HandleIntake", () => oIntake = Hooks.Method(c, "HandleIntake", 4, (Intake)((self, kind, sender, r, host, mi) => {
                T($"HandleIntake kind={kind & 0xFF} sender={sender} host={host}"); oIntake(self, kind, sender, r, host, mi);
            })));
            Custody oCustody = null;
            Try("HandleCustody", () => oCustody = Hooks.Method(c, "HandleCustody", 4, (Custody)((self, sender, p, r, host, mi) => {
                T($"HandleCustody sender={sender} player={S(p)} host={host}"); oCustody(self, sender, p, r, host, mi);
            })));
            Decide oDecide = null;
            Try("Decide", () => oDecide = Hooks.Method(c, "Decide", 1, (Decide)((self, accepted, mi) => {
                T($"Decide accepted={accepted}"); oDecide(self, accepted, mi);
            })));
            InstallLateGame(w);
            BeginFlight oBegin = null;
            Try("BeginCanisterFlight", () => oBegin = Hooks.Method(w, "BeginCanisterFlight", 2, (BeginFlight)((self, p, id, mi) => {
                var r = oBegin(self, p, id, mi); T($"BeginCanisterFlight player={S(p)} id={id} -> {r}"); return r;
            })));
            Carrier oCarrier = null;
            Try("CanisterCarrier", () => oCarrier = Hooks.Method(w, "CanisterCarrier", 1, (Carrier)((self, id, mi) => {
                var r = oCarrier(self, id, mi); if (Due("carrier" + id, 250)) T($"CanisterCarrier id={id} -> {S(r)}"); return r;
            })));
            Flight oFlight = null;
            Try("HandleFlight", () => oFlight = Hooks.Method(c, "HandleFlight", 3, (Flight)((self, r, p, host, mi) => {
                if (Due("flight" + S(p), 250)) T($"HandleFlight player={S(p)} host={host}"); oFlight(self, r, p, host, mi);
            })));
            Log.Info("[trace] crew decision tracing enabled (" + keep.Count + " hooks)");
        }
    

        static void InstallLateGame(IntPtr w)
        {
            BringOutD oBring = null;
            Try("BringOut", () => oBring = Hooks.Method(w, "BringOut", 3, (BringOutD)((self, view, v, storage, mi) => {
                var r = oBring(self, view, v, storage, mi); T($"BringOut vehicle={v} storage={S(storage)} -> {(r == IntPtr.Zero ? "null" : "ok")}"); return r;
            })));
            TakeD oTake = null;
            Try("TakeVehicle", () => oTake = Hooks.Method(w, "TakeVehicle", 2, (TakeD)((self, taker, h, mi) => {
                var r = oTake(self, taker, h, mi); T($"TakeVehicle -> {(r == IntPtr.Zero ? "null" : "ok")}"); return r;
            })));
            Int2ObjMsg oRecall = null;
            Try("RecallGarageVehicle/4", () => oRecall = Hooks.Method(w, "RecallGarageVehicle", 4, (Int2ObjMsg)((self, g, v, view, msg, mi) => {
                var r = oRecall(self, g, v, view, msg, mi); T($"RecallGarageVehicle garage={g} vehicle={v} -> {r} msg={O(msg)}"); return r;
            })));
            ObjObjMsg oRecall3 = null;
            Try("RecallGarageVehicle/3", () => oRecall3 = Hooks.Method(w, "RecallGarageVehicle", 3, (ObjObjMsg)((self, owned, view, msg, mi) => {
                var r = oRecall3(self, owned, view, msg, mi); T($"RecallGarageVehicle(owned) -> {r} msg={O(msg)}"); return r;
            })));
            ObjMsg oRecallTo = null;
            Try("RecallToGarage", () => oRecallTo = Hooks.Method(w, "RecallToGarage", 2, (ObjMsg)((self, st, msg, mi) => {
                var r = oRecallTo(self, st, msg, mi); T($"RecallToGarage storage={S(st)} -> {r} msg={O(msg)}"); return r;
            })));
            ObjMsg oRemove = null;
            Try("RemoveOwnedVehicle", () => oRemove = Hooks.Method(w, "RemoveOwnedVehicle", 2, (ObjMsg)((self, st, msg, mi) => {
                var r = oRemove(self, st, msg, mi); T($"RemoveOwnedVehicle storage={S(st)} -> {r} msg={O(msg)}"); return r;
            })));
            BuildBelt oBuild = null;
            Try("TryBuildConveyor", () => oBuild = Hooks.Method(w, "TryBuildConveyor", 4, (BuildBelt)((self, b, plan, reason, id, mi) => {
                var r = oBuild(self, b, plan, reason, id, mi); T($"TryBuildConveyor builder={(b == IntPtr.Zero ? "null" : "walker")} -> {r} id={(id == IntPtr.Zero ? 0 : *(int*)id)} reason={O(reason)}"); return r;
            })));
            Upgrade oUp = null;
            Try("TryUpgradeConveyor", () => oUp = Hooks.Method(w, "TryUpgradeConveyor", 4, (Upgrade)((self, b, id, mark, reason, mi) => {
                var r = oUp(self, b, id, mark, reason, mi); T($"TryUpgradeConveyor id={id} mark={mark} -> {r} reason={O(reason)}"); return r;
            })));
            UpgradeLine oUpLine = null;
            Try("TryUpgradeConveyorLine", () => oUpLine = Hooks.Method(w, "TryUpgradeConveyorLine", 5, (UpgradeLine)((self, b, id, mark, reason, count, mi) => {
                var r = oUpLine(self, b, id, mark, reason, count, mi); T($"TryUpgradeConveyorLine id={id} mark={mark} -> {r} count={(count == IntPtr.Zero ? 0 : *(int*)count)} reason={O(reason)}"); return r;
            })));
            Dismantle oDismantle = null;
            Try("DismantleBelt", () => oDismantle = Hooks.Method(w, "DismantleBelt", 4, (Dismantle)((self, belt, p, poured, left, mi) => {
                oDismantle(self, belt, p, poured, left, mi);
                T($"DismantleBelt player={S(p)} poured={(poured == IntPtr.Zero ? 0 : *(double*)poured):0.###} left={(left == IntPtr.Zero ? 0 : *(double*)left):0.###}");
            })));
            ObjObj oRecovery = null;
            Try("FinishRecovery", () => oRecovery = Hooks.Method(w, "FinishRecovery", 2, (ObjObj)((self, p, cargo, mi) => {
                T($"FinishRecovery player={S(p)}"); oRecovery(self, p, cargo, mi);
            })));
            ObjMsgInt oResearch = null;
            Try("PutAllInResearch", () => oResearch = Hooks.Method(w, "PutAllInResearch", 3, (ObjMsgInt)((self, p, msg, lab, mi) => {
                var r = oResearch(self, p, msg, lab, mi); T($"PutAllInResearch player={S(p)} lab={lab} -> {r} msg={O(msg)}"); return r;
            })));
            ObjIntInt oSupply = null;
            Try("SetSupplyMaterial", () => oSupply = Hooks.Method(w, "SetSupplyMaterial", 3, (ObjIntInt)((self, p, id, cargo, mi) => {
                var r = oSupply(self, p, id, cargo, mi); T($"SetSupplyMaterial player={S(p)} id={id} cargo={cargo & 0xFF} -> {r}"); return r;
            })));
            Launch oLaunch = null;
            Try("TryLaunchDust", () => oLaunch = Hooks.Method(w, "TryLaunchDust", 1, (Launch)((self, cap, mi) => {
                var r = oLaunch(self, cap, mi); T($"TryLaunchDust capacity={cap:0.###} -> {r}"); return r;
            })));
            LaunchWorth oLaunchWorth = null;
            Try("TryLaunchDustWorth", () => oLaunchWorth = Hooks.Method(w, "TryLaunchDustWorth", 2, (LaunchWorth)((self, cap, worth, mi) => {
                var r = oLaunchWorth(self, cap, worth, mi); T($"TryLaunchDustWorth capacity={cap:0.###} -> {r}"); return r;
            })));
            Int3Msg oBatch = null;
            Try("CreativeBatch", () => oBatch = Hooks.Method(w, "CreativeBatch", 4, (Int3Msg)((self, k, recipe, batches, msg, mi) => {
                var r = oBatch(self, k, recipe, batches, msg, mi); T($"CreativeBatch kind={k} recipe={recipe} batches={batches} -> {r} msg={O(msg)}"); return r;
            })));
            Int2Msg oCargo = null;
            Try("CreativeCargo", () => oCargo = Hooks.Method(w, "CreativeCargo", 3, (Int2Msg)((self, cargo, count, msg, mi) => {
                var r = oCargo(self, cargo, count, msg, mi); T($"CreativeCargo cargo={cargo & 0xFF} count={count} -> {r} msg={O(msg)}"); return r;
            })));
            ObjOutOut oEquip = null;
            Try("CreativeEquipTool", () => oEquip = Hooks.Method(w, "CreativeEquipTool", 3, (ObjOutOut)((self, id, slot, msg, mi) => {
                var r = oEquip(self, id, slot, msg, mi); T($"CreativeEquipTool id={S(id)} -> {r} slot={(slot == IntPtr.Zero ? 0 : *(int*)slot)} msg={O(msg)}"); return r;
            })));
        }
    }
}
