using System;
using System.Reflection;
using ColossalFramework;
using HarmonyLib;
using UnityEngine;
using SharedStopEnabler.Util;

namespace SharedStopEnabler.StopSelection.Patch
{
    [HarmonyPatch]
    class PathManagerPatch_FindPathPosition
    {
        private static MethodBase FindTarget() => AccessTools.Method(typeof(PathManager), "FindPathPosition",
            new Type[] { typeof(Vector3), typeof(ItemClass.Service), typeof(ItemClass.Service), typeof(NetInfo.LaneType),
                typeof(VehicleInfo.VehicleType), typeof(VehicleInfo.VehicleCategory), typeof(VehicleInfo.VehicleType),
                typeof(bool), typeof(bool), typeof(float), typeof(bool), typeof(bool),
                typeof(PathUnit.Position).MakeByRefType(), typeof(PathUnit.Position).MakeByRefType(),
                typeof(float).MakeByRefType(), typeof(float).MakeByRefType() });

        static bool Prepare()
        {
            if (FindTarget() != null) return true;
            Log.Info("Legacy FindPathPosition overload not found; skipping optional lane correction.");
            return false;
        }

        static MethodBase TargetMethod() => FindTarget();

        static void Postfix(bool __result, Vector3 position, ref PathUnit.Position pathPosA,
            ref float distanceSqrA, VehicleInfo.VehicleType stopType, VehicleInfo.VehicleCategory vehicleCategory)
        {
            if (!__result || stopType != VehicleInfo.VehicleType.Car || pathPosA.m_segment == 0) return;
            var net = Singleton<NetManager>.instance;
            var segment = net.m_segments.m_buffer[pathPosA.m_segment];
            var info = segment.Info;
            int stop = pathPosA.m_lane;
            if (info == null || info.m_lanes == null || info.m_sortedLanes == null ||
                stop >= info.m_lanes.Length || !LegacyStopTypes.IsAdded(info.m_lanes[stop])) return;

            if (!segment.GetClosestLanePosition(position, NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle,
                VehicleInfo.VehicleType.Car, vehicleCategory, out Vector3 pos, out uint laneID,
                out int laneindex, out float laneOffset)) return;
            if (laneindex < 0 || laneindex >= info.m_lanes.Length || !LegacyStopTypes.IsCarLane(info.m_lanes[laneindex])) return;

            var driving = info.m_lanes[laneindex];
            int stopLane = Array.FindIndex(info.m_sortedLanes, s => s == stop);
            int drivingLane = Array.FindIndex(info.m_sortedLanes, s => s == laneindex);
            if (stopLane < 0 || drivingLane < 0) return;

            int step;
            if (driving.m_direction == NetInfo.Direction.Backward && stopLane > drivingLane) step = -1;
            else if (driving.m_direction == NetInfo.Direction.Forward && stopLane < drivingLane) step = 1;
            else return;

            int candidate = LegacyStopTypes.Adjacent(info, drivingLane, step);
            if (candidate < 0 || candidate > byte.MaxValue || candidate == stop) return;
            var target = info.m_lanes[candidate];
            if (!LegacyStopTypes.IsPedestrian(target) || !LegacyStopTypes.Touches(driving, target) ||
                (target.m_stopType & VehicleInfo.VehicleType.Car) == 0) return;

            uint targetLane = segment.m_lanes;
            for (int i = 0; i < candidate && targetLane != 0; i++)
                targetLane = net.m_lanes.m_buffer[targetLane].m_nextLane;
            if (targetLane == 0) return;

            net.m_lanes.m_buffer[targetLane].GetClosestPosition(position, out Vector3 targetPosition, out float targetOffset);
            pathPosA.m_lane = (byte)candidate;
            pathPosA.m_offset = (byte)Mathf.Clamp(Mathf.RoundToInt(targetOffset * 255f), 0, 255);
            distanceSqrA = (targetPosition - position).sqrMagnitude;
        }
    }
}
