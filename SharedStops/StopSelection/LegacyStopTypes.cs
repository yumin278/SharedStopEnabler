using System;
using System.Collections.Generic;
using UnityEngine;
using SharedStopEnabler.Util;

namespace SharedStopEnabler.StopSelection
{
    // Only lanes to which SSE itself adds Car are eligible for legacy path correction.
    internal static class LegacyStopTypes
    {
        private static readonly HashSet<NetInfo.Lane> added = new HashSet<NetInfo.Lane>();
        private const NetInfo.LaneType Driving = NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle;

        internal static bool IsAdded(NetInfo.Lane lane) => lane != null && added.Contains(lane);

        internal static bool IsDriving(NetInfo.Lane lane) =>
            lane != null && (lane.m_laneType & Driving) != 0 && lane.m_vehicleType != VehicleInfo.VehicleType.None;

        internal static bool IsCarLane(NetInfo.Lane lane) =>
            IsDriving(lane) && (lane.m_vehicleType & VehicleInfo.VehicleType.Car) != 0;

        internal static bool IsPedestrian(NetInfo.Lane lane) =>
            lane != null && lane.m_vehicleType == VehicleInfo.VehicleType.None &&
            (lane.m_laneType & NetInfo.LaneType.Pedestrian) != 0;

        // Ignore decorative/helper lanes, but never pass through another usable lane.
        internal static bool IsHelper(NetInfo.Lane lane) =>
            lane != null && lane.m_stopType == VehicleInfo.VehicleType.None &&
            !IsDriving(lane) && !IsPedestrian(lane) &&
            (lane.m_vehicleType == VehicleInfo.VehicleType.None || lane.m_width <= 0.1f);

        internal static int Adjacent(NetInfo info, int sortedIndex, int step)
        {
            for (int i = sortedIndex + step; i >= 0 && i < info.m_sortedLanes.Length; i += step)
            {
                int index = info.m_sortedLanes[i];
                if (index < 0 || index >= info.m_lanes.Length || info.m_lanes[index] == null) return -1;
                if (!IsHelper(info.m_lanes[index])) return index;
            }
            return -1;
        }

        internal static bool Touches(NetInfo.Lane a, NetInfo.Lane b)
        {
            // Do not jump across a real physical median/other gap just because its
            // decorative lane is not routable. A small curb/rounding gap is fine.
            return Math.Abs(a.m_position - b.m_position) - (a.m_width + b.m_width) * 0.5f <= 0.5f;
        }

        internal static bool HasAuthoredInteriorCarStop(NetInfo info)
        {
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            foreach (var lane in info.m_lanes)
            {
                if (!IsDriving(lane)) continue;
                left = Math.Min(left, lane.m_position);
                right = Math.Max(right, lane.m_position);
            }

            foreach (var lane in info.m_lanes)
            {
                if (lane == null || IsAdded(lane) ||
                    (lane.m_stopType & VehicleInfo.VehicleType.Car) == 0) continue;
                if (lane.m_position > left + 0.01f && lane.m_position < right - 0.01f)
                    return true;
            }
            return false;
        }

        internal static void Initialize()
        {
            foreach (var info in Resources.FindObjectsOfTypeAll<NetInfo>())
            {
                if (info == null || !info.m_hasPedestrianLanes ||
                    info.m_lanes == null || info.m_sortedLanes == null ||
                    info.m_sortedLanes.Length < 3 ||
                    (!(info.m_netAI is RoadAI) && !(info.m_netAI is RoadBridgeAI)) ||
                    HasAuthoredInteriorCarStop(info)) continue;

                for (int i = 1; i < info.m_sortedLanes.Length - 1; i++)
                {
                    int index = info.m_sortedLanes[i];
                    if (index < 0 || index >= info.m_lanes.Length) continue;
                    var lane = info.m_lanes[index];
                    if (!IsPedestrian(lane) || (lane.m_stopType & VehicleInfo.VehicleType.Car) != 0) continue;

                    int a = Adjacent(info, i, -1), b = Adjacent(info, i, 1);
                    if (a < 0 || b < 0 || !IsCarLane(info.m_lanes[a]) || !IsCarLane(info.m_lanes[b]) ||
                        !Touches(lane, info.m_lanes[a]) || !Touches(lane, info.m_lanes[b])) continue;

                    lane.m_stopType |= VehicleInfo.VehicleType.Car;
                    added.Add(lane);
                }
            }
            Log.Info("Legacy central Car stop lanes added: " + added.Count);
        }

        internal static void Restore()
        {
            foreach (var lane in added) lane.m_stopType &= ~VehicleInfo.VehicleType.Car;
            added.Clear();
        }
    }
}
