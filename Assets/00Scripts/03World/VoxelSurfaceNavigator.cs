using System;
using System.Collections.Generic;
using UnityEngine;

public struct SpiderSurfaceWaypoint
{
    public SpiderSurfaceWaypoint(Vector3 position, Vector3 surfaceNormal, int faceId)
    {
        Position = position;
        SurfaceNormal = surfaceNormal;
        FaceId = faceId;
    }

    public Vector3 Position { get; }
    public Vector3 SurfaceNormal { get; }
    public int FaceId { get; }
}

internal sealed class VoxelSurfaceNavigator
{
    private static readonly Vector3Int[] FaceOffsets =
    {
        Vector3Int.right,
        Vector3Int.left,
        Vector3Int.up,
        Vector3Int.down,
        new Vector3Int(0, 0, 1),
        new Vector3Int(0, 0, -1)
    };

    private static readonly Vector3[] FaceNormals =
    {
        Vector3.right,
        Vector3.left,
        Vector3.up,
        Vector3.down,
        Vector3.forward,
        Vector3.back
    };

    private const float MinimumSurfaceOffset = 0.02f;
    private const float TurnCornerOffsetMultiplier = 1.41421356f;

    private int worldSize;
    private Transform worldTransform;
    private bool[] faceExists;
    private SurfaceFace[] faces;
    private List<SurfaceConnection>[] connections;
    private int[] visitedSearches;
    private int[] closedSearches;
    private float[] pathCosts;
    private int[] parents;
    private Vector3[] parentEdgeCenters;
    private int currentSearchId;

    private readonly List<OpenNode> openNodes = new List<OpenNode>();
    private readonly List<int> activeFaceIds = new List<int>();
    private readonly List<int> reconstructedNodeIds = new List<int>();
    private readonly List<Vector3> reconstructedEdgeCenters = new List<Vector3>();

    public bool IsReady { get; private set; }
    public int Version { get; private set; }

    public void Rebuild(
        int requestedWorldSize,
        Transform owningTransform,
        Func<Vector3Int, bool> isVoxelPresent)
    {
        worldSize = Mathf.Max(1, requestedWorldSize);
        worldTransform = owningTransform;
        EnsureStorage(worldSize * worldSize * worldSize * FaceOffsets.Length);

        Array.Clear(faceExists, 0, faceExists.Length);
        activeFaceIds.Clear();

        for (int nodeId = 0; nodeId < connections.Length; nodeId++)
        {
            connections[nodeId]?.Clear();
        }

        Dictionary<VoxelEdgeKey, List<int>> facesByEdge =
            new Dictionary<VoxelEdgeKey, List<int>>();

        for (int x = 0; x < worldSize; x++)
        {
            for (int y = 0; y < worldSize; y++)
            {
                for (int z = 0; z < worldSize; z++)
                {
                    Vector3Int voxelPosition = new Vector3Int(x, y, z);

                    if (!isVoxelPresent(voxelPosition))
                    {
                        continue;
                    }

                    for (int faceIndex = 0; faceIndex < FaceOffsets.Length; faceIndex++)
                    {
                        if (isVoxelPresent(voxelPosition + FaceOffsets[faceIndex]))
                        {
                            continue;
                        }

                        int faceId = GetFaceId(voxelPosition, faceIndex);
                        faceExists[faceId] = true;
                        faces[faceId] = new SurfaceFace(voxelPosition, faceIndex);
                        activeFaceIds.Add(faceId);
                        AddFaceEdges(facesByEdge, faceId, voxelPosition, faceIndex);
                    }
                }
            }
        }

        foreach (KeyValuePair<VoxelEdgeKey, List<int>> edgePair in facesByEdge)
        {
            List<int> edgeFaces = edgePair.Value;
            Vector3 edgeCenter = edgePair.Key.Center;

            for (int firstIndex = 0; firstIndex < edgeFaces.Count; firstIndex++)
            {
                int firstFaceId = edgeFaces[firstIndex];
                Vector3 firstNormal = GetFaceNormal(firstFaceId);

                for (int secondIndex = firstIndex + 1;
                    secondIndex < edgeFaces.Count;
                    secondIndex++)
                {
                    int secondFaceId = edgeFaces[secondIndex];
                    Vector3 secondNormal = GetFaceNormal(secondFaceId);

                    // Opposing faces do not form one continuous crawlable surface.
                    if (Vector3.Dot(firstNormal, secondNormal) < -0.99f)
                    {
                        continue;
                    }

                    AddConnection(firstFaceId, secondFaceId, edgeCenter);
                    AddConnection(secondFaceId, firstFaceId, edgeCenter);
                }
            }
        }

        activeFaceIds.Sort();
        IsReady = activeFaceIds.Count > 0;

        Version++;
    }

    public void Clear()
    {
        IsReady = false;
        Version++;
    }

    public bool TryGetClosestFace(Vector3 worldPosition, out int faceId)
    {
        faceId = -1;

        if (!IsReady || worldTransform == null)
        {
            return false;
        }

        Vector3 localPosition = worldTransform.InverseTransformPoint(worldPosition);
        float closestDistanceSquared = float.MaxValue;

        foreach (int candidateFaceId in activeFaceIds)
        {
            float distanceSquared =
                (GetFaceCenterLocal(candidateFaceId) - localPosition).sqrMagnitude;

            if (distanceSquared < closestDistanceSquared)
            {
                closestDistanceSquared = distanceSquared;
                faceId = candidateFaceId;
            }
        }

        return faceId >= 0;
    }

    public bool TryGetFaceId(Vector3Int voxelPosition, Vector3 localNormal, out int faceId)
    {
        faceId = -1;

        if (!IsReady || !TryGetFaceIndex(localNormal, out int faceIndex) ||
            !IsInBounds(voxelPosition))
        {
            return false;
        }

        int candidateFaceId = GetFaceId(voxelPosition, faceIndex);

        if (!faceExists[candidateFaceId])
        {
            return false;
        }

        faceId = candidateFaceId;
        return true;
    }

    public bool TryGetWaypoint(int faceId, float surfaceOffset, out SpiderSurfaceWaypoint waypoint)
    {
        waypoint = default;

        if (!IsReady || !IsValidFaceId(faceId) || worldTransform == null)
        {
            return false;
        }

        waypoint = CreateWaypoint(
            GetFaceCenterLocal(faceId) + (GetFaceNormal(faceId) * GetSurfaceOffset(surfaceOffset)),
            GetFaceNormal(faceId),
            faceId);
        return true;
    }

    public bool TryBuildPath(
        Vector3 startWorldPosition,
        Vector3 targetWorldPosition,
        int preferredStartFaceId,
        int preferredTargetFaceId,
        float surfaceOffset,
        List<SpiderSurfaceWaypoint> waypoints,
        out int resolvedStartFaceId,
        out SpiderSurfaceWaypoint targetWaypoint)
    {
        waypoints.Clear();
        resolvedStartFaceId = -1;
        targetWaypoint = default;

        int startFaceId = IsValidFaceId(preferredStartFaceId)
            ? preferredStartFaceId
            : -1;

        if (startFaceId < 0 && !TryGetClosestFace(startWorldPosition, out startFaceId))
        {
            return false;
        }

        int targetFaceId = preferredTargetFaceId;

        if (!IsValidFaceId(targetFaceId) && !TryGetClosestFace(targetWorldPosition, out targetFaceId))
        {
            return false;
        }

        if (!TryFindPath(startFaceId, targetFaceId))
        {
            return false;
        }

        resolvedStartFaceId = startFaceId;
        float clampedSurfaceOffset = GetSurfaceOffset(surfaceOffset);

        if (reconstructedNodeIds.Count == 1)
        {
            AddWaypoint(
                waypoints,
                GetFaceCenterLocal(targetFaceId) +
                    (GetFaceNormal(targetFaceId) * clampedSurfaceOffset),
                GetFaceNormal(targetFaceId),
                targetFaceId);
        }

        for (int pathIndex = 1; pathIndex < reconstructedNodeIds.Count; pathIndex++)
        {
            int previousFaceId = reconstructedNodeIds[pathIndex - 1];
            int nextFaceId = reconstructedNodeIds[pathIndex];
            Vector3 previousNormal = GetFaceNormal(previousFaceId);
            Vector3 nextNormal = GetFaceNormal(nextFaceId);
            Vector3 edgeCenter = reconstructedEdgeCenters[pathIndex - 1];

            if (Vector3.Dot(previousNormal, nextNormal) < 0.99f)
            {
                AddWaypoint(
                    waypoints,
                    edgeCenter + (previousNormal * clampedSurfaceOffset),
                    previousNormal,
                    previousFaceId);

                Vector3 cornerNormal = (previousNormal + nextNormal).normalized;
                AddWaypoint(
                    waypoints,
                    edgeCenter + (cornerNormal *
                        (clampedSurfaceOffset * TurnCornerOffsetMultiplier)),
                    cornerNormal,
                    previousFaceId);

                AddWaypoint(
                    waypoints,
                    edgeCenter + (nextNormal * clampedSurfaceOffset),
                    nextNormal,
                    nextFaceId);
            }

            AddWaypoint(
                waypoints,
                GetFaceCenterLocal(nextFaceId) + (nextNormal * clampedSurfaceOffset),
                nextNormal,
                nextFaceId);
        }

        return TryGetWaypoint(targetFaceId, clampedSurfaceOffset, out targetWaypoint);
    }

    private void EnsureStorage(int requiredNodeCapacity)
    {
        if (faceExists != null && faceExists.Length == requiredNodeCapacity)
        {
            return;
        }

        faceExists = new bool[requiredNodeCapacity];
        faces = new SurfaceFace[requiredNodeCapacity];
        connections = new List<SurfaceConnection>[requiredNodeCapacity];
        visitedSearches = new int[requiredNodeCapacity];
        closedSearches = new int[requiredNodeCapacity];
        pathCosts = new float[requiredNodeCapacity];
        parents = new int[requiredNodeCapacity];
        parentEdgeCenters = new Vector3[requiredNodeCapacity];
        currentSearchId = 0;
    }

    private bool TryFindPath(int startFaceId, int targetFaceId)
    {
        reconstructedNodeIds.Clear();
        reconstructedEdgeCenters.Clear();
        openNodes.Clear();

        int searchId = GetNextSearchId();
        visitedSearches[startFaceId] = searchId;
        pathCosts[startFaceId] = 0f;
        parents[startFaceId] = -1;
        PushOpenNode(startFaceId, GetHeuristicCost(startFaceId, targetFaceId));

        while (TryPopOpenNode(out OpenNode openNode))
        {
            int currentFaceId = openNode.FaceId;

            if (closedSearches[currentFaceId] == searchId)
            {
                continue;
            }

            if (currentFaceId == targetFaceId)
            {
                ReconstructPath(startFaceId, targetFaceId);
                return true;
            }

            closedSearches[currentFaceId] = searchId;
            List<SurfaceConnection> currentConnections = connections[currentFaceId];

            if (currentConnections == null)
            {
                continue;
            }

            foreach (SurfaceConnection connection in currentConnections)
            {
                int nextFaceId = connection.FaceId;

                if (closedSearches[nextFaceId] == searchId)
                {
                    continue;
                }

                float candidateCost = pathCosts[currentFaceId] +
                    GetTraversalCost(currentFaceId, nextFaceId);

                if (visitedSearches[nextFaceId] == searchId &&
                    candidateCost >= pathCosts[nextFaceId])
                {
                    continue;
                }

                visitedSearches[nextFaceId] = searchId;
                pathCosts[nextFaceId] = candidateCost;
                parents[nextFaceId] = currentFaceId;
                parentEdgeCenters[nextFaceId] = connection.LocalEdgeCenter;
                PushOpenNode(
                    nextFaceId,
                    candidateCost + GetHeuristicCost(nextFaceId, targetFaceId));
            }
        }

        return false;
    }

    private int GetNextSearchId()
    {
        if (currentSearchId == int.MaxValue)
        {
            Array.Clear(visitedSearches, 0, visitedSearches.Length);
            Array.Clear(closedSearches, 0, closedSearches.Length);
            currentSearchId = 0;
        }

        return ++currentSearchId;
    }

    private void ReconstructPath(int startFaceId, int targetFaceId)
    {
        int currentFaceId = targetFaceId;

        while (currentFaceId != startFaceId)
        {
            reconstructedNodeIds.Add(currentFaceId);
            reconstructedEdgeCenters.Add(parentEdgeCenters[currentFaceId]);
            currentFaceId = parents[currentFaceId];
        }

        reconstructedNodeIds.Add(startFaceId);
        reconstructedNodeIds.Reverse();
        reconstructedEdgeCenters.Reverse();
    }

    private float GetTraversalCost(int firstFaceId, int secondFaceId)
    {
        float distance = Vector3.Distance(
            GetFaceCenterLocal(firstFaceId),
            GetFaceCenterLocal(secondFaceId));

        return distance +
            (Vector3.Dot(GetFaceNormal(firstFaceId), GetFaceNormal(secondFaceId)) < 0.99f
                ? 0.25f
                : 0f);
    }

    private float GetHeuristicCost(int faceId, int targetFaceId)
    {
        return Vector3.Distance(GetFaceCenterLocal(faceId), GetFaceCenterLocal(targetFaceId));
    }

    private void PushOpenNode(int faceId, float priority)
    {
        OpenNode openNode = new OpenNode(faceId, priority);
        openNodes.Add(openNode);
        int index = openNodes.Count - 1;

        while (index > 0)
        {
            int parentIndex = (index - 1) / 2;

            if (openNodes[parentIndex].Priority <= priority)
            {
                break;
            }

            openNodes[index] = openNodes[parentIndex];
            index = parentIndex;
        }

        openNodes[index] = openNode;
    }

    private bool TryPopOpenNode(out OpenNode openNode)
    {
        if (openNodes.Count == 0)
        {
            openNode = default;
            return false;
        }

        openNode = openNodes[0];
        OpenNode lastOpenNode = openNodes[openNodes.Count - 1];
        openNodes.RemoveAt(openNodes.Count - 1);

        if (openNodes.Count == 0)
        {
            return true;
        }

        int index = 0;

        while (true)
        {
            int leftChildIndex = (index * 2) + 1;

            if (leftChildIndex >= openNodes.Count)
            {
                break;
            }

            int rightChildIndex = leftChildIndex + 1;
            int smallestChildIndex = rightChildIndex < openNodes.Count &&
                openNodes[rightChildIndex].Priority < openNodes[leftChildIndex].Priority
                ? rightChildIndex
                : leftChildIndex;

            if (lastOpenNode.Priority <= openNodes[smallestChildIndex].Priority)
            {
                break;
            }

            openNodes[index] = openNodes[smallestChildIndex];
            index = smallestChildIndex;
        }

        openNodes[index] = lastOpenNode;
        return true;
    }

    private void AddConnection(int fromFaceId, int toFaceId, Vector3 localEdgeCenter)
    {
        List<SurfaceConnection> faceConnections = connections[fromFaceId];

        if (faceConnections == null)
        {
            faceConnections = new List<SurfaceConnection>();
            connections[fromFaceId] = faceConnections;
        }

        foreach (SurfaceConnection existingConnection in faceConnections)
        {
            if (existingConnection.FaceId == toFaceId)
            {
                return;
            }
        }

        faceConnections.Add(new SurfaceConnection(toFaceId, localEdgeCenter));
    }

    private void AddFaceEdges(
        Dictionary<VoxelEdgeKey, List<int>> facesByEdge,
        int faceId,
        Vector3Int voxelPosition,
        int faceIndex)
    {
        GetFaceCorners(
            voxelPosition,
            faceIndex,
            out Vector3Int firstCorner,
            out Vector3Int secondCorner,
            out Vector3Int thirdCorner,
            out Vector3Int fourthCorner);

        AddFaceToEdge(facesByEdge, new VoxelEdgeKey(firstCorner, secondCorner), faceId);
        AddFaceToEdge(facesByEdge, new VoxelEdgeKey(secondCorner, thirdCorner), faceId);
        AddFaceToEdge(facesByEdge, new VoxelEdgeKey(thirdCorner, fourthCorner), faceId);
        AddFaceToEdge(facesByEdge, new VoxelEdgeKey(fourthCorner, firstCorner), faceId);
    }

    private static void AddFaceToEdge(
        Dictionary<VoxelEdgeKey, List<int>> facesByEdge,
        VoxelEdgeKey edge,
        int faceId)
    {
        if (!facesByEdge.TryGetValue(edge, out List<int> edgeFaces))
        {
            edgeFaces = new List<int>();
            facesByEdge.Add(edge, edgeFaces);
        }

        edgeFaces.Add(faceId);
    }

    private static void GetFaceCorners(
        Vector3Int voxelPosition,
        int faceIndex,
        out Vector3Int firstCorner,
        out Vector3Int secondCorner,
        out Vector3Int thirdCorner,
        out Vector3Int fourthCorner)
    {
        int x = voxelPosition.x;
        int y = voxelPosition.y;
        int z = voxelPosition.z;

        switch (faceIndex)
        {
            case 0:
                firstCorner = new Vector3Int(x + 1, y, z);
                secondCorner = new Vector3Int(x + 1, y + 1, z);
                thirdCorner = new Vector3Int(x + 1, y + 1, z + 1);
                fourthCorner = new Vector3Int(x + 1, y, z + 1);
                return;
            case 1:
                firstCorner = new Vector3Int(x, y, z + 1);
                secondCorner = new Vector3Int(x, y + 1, z + 1);
                thirdCorner = new Vector3Int(x, y + 1, z);
                fourthCorner = new Vector3Int(x, y, z);
                return;
            case 2:
                firstCorner = new Vector3Int(x, y + 1, z);
                secondCorner = new Vector3Int(x, y + 1, z + 1);
                thirdCorner = new Vector3Int(x + 1, y + 1, z + 1);
                fourthCorner = new Vector3Int(x + 1, y + 1, z);
                return;
            case 3:
                firstCorner = new Vector3Int(x, y, z + 1);
                secondCorner = new Vector3Int(x, y, z);
                thirdCorner = new Vector3Int(x + 1, y, z);
                fourthCorner = new Vector3Int(x + 1, y, z + 1);
                return;
            case 4:
                firstCorner = new Vector3Int(x + 1, y, z + 1);
                secondCorner = new Vector3Int(x + 1, y + 1, z + 1);
                thirdCorner = new Vector3Int(x, y + 1, z + 1);
                fourthCorner = new Vector3Int(x, y, z + 1);
                return;
            default:
                firstCorner = new Vector3Int(x, y, z);
                secondCorner = new Vector3Int(x, y + 1, z);
                thirdCorner = new Vector3Int(x + 1, y + 1, z);
                fourthCorner = new Vector3Int(x + 1, y, z);
                return;
        }
    }

    private int GetFaceId(Vector3Int voxelPosition, int faceIndex)
    {
        return ((voxelPosition.x + (voxelPosition.y * worldSize) +
            (voxelPosition.z * worldSize * worldSize)) * FaceOffsets.Length) + faceIndex;
    }

    private bool IsInBounds(Vector3Int voxelPosition)
    {
        return voxelPosition.x >= 0 && voxelPosition.x < worldSize &&
            voxelPosition.y >= 0 && voxelPosition.y < worldSize &&
            voxelPosition.z >= 0 && voxelPosition.z < worldSize;
    }

    private bool IsValidFaceId(int faceId)
    {
        return faceExists != null && faceId >= 0 && faceId < faceExists.Length &&
            faceExists[faceId];
    }

    private Vector3 GetFaceCenterLocal(int faceId)
    {
        SurfaceFace face = faces[faceId];
        return (Vector3)face.VoxelPosition + (Vector3.one * 0.5f) +
            (FaceNormals[face.FaceIndex] * 0.5f);
    }

    private Vector3 GetFaceNormal(int faceId)
    {
        return FaceNormals[faces[faceId].FaceIndex];
    }

    private SpiderSurfaceWaypoint CreateWaypoint(
        Vector3 localPosition,
        Vector3 localNormal,
        int faceId)
    {
        Vector3 worldNormal = worldTransform.TransformDirection(localNormal).normalized;
        return new SpiderSurfaceWaypoint(
            worldTransform.TransformPoint(localPosition),
            worldNormal,
            faceId);
    }

    private void AddWaypoint(
        List<SpiderSurfaceWaypoint> waypoints,
        Vector3 localPosition,
        Vector3 localNormal,
        int faceId)
    {
        SpiderSurfaceWaypoint waypoint = CreateWaypoint(localPosition, localNormal, faceId);

        if (waypoints.Count > 0 &&
            (waypoints[waypoints.Count - 1].Position - waypoint.Position).sqrMagnitude <= 0.000001f)
        {
            waypoints[waypoints.Count - 1] = waypoint;
            return;
        }

        waypoints.Add(waypoint);
    }

    private static float GetSurfaceOffset(float requestedOffset)
    {
        return Mathf.Max(MinimumSurfaceOffset, requestedOffset);
    }

    private static bool TryGetFaceIndex(Vector3 normal, out int faceIndex)
    {
        Vector3 absoluteNormal = new Vector3(
            Mathf.Abs(normal.x),
            Mathf.Abs(normal.y),
            Mathf.Abs(normal.z));

        if (absoluteNormal.x >= absoluteNormal.y && absoluteNormal.x >= absoluteNormal.z)
        {
            faceIndex = normal.x >= 0f ? 0 : 1;
            return true;
        }

        if (absoluteNormal.y >= absoluteNormal.z)
        {
            faceIndex = normal.y >= 0f ? 2 : 3;
            return true;
        }

        faceIndex = normal.z >= 0f ? 4 : 5;
        return true;
    }

    private readonly struct SurfaceFace
    {
        public SurfaceFace(Vector3Int voxelPosition, int faceIndex)
        {
            VoxelPosition = voxelPosition;
            FaceIndex = faceIndex;
        }

        public Vector3Int VoxelPosition { get; }
        public int FaceIndex { get; }
    }

    private readonly struct SurfaceConnection
    {
        public SurfaceConnection(int faceId, Vector3 localEdgeCenter)
        {
            FaceId = faceId;
            LocalEdgeCenter = localEdgeCenter;
        }

        public int FaceId { get; }
        public Vector3 LocalEdgeCenter { get; }
    }

    private readonly struct OpenNode
    {
        public OpenNode(int faceId, float priority)
        {
            FaceId = faceId;
            Priority = priority;
        }

        public int FaceId { get; }
        public float Priority { get; }
    }

    private readonly struct VoxelEdgeKey : IEquatable<VoxelEdgeKey>
    {
        private readonly Vector3Int firstCorner;
        private readonly Vector3Int secondCorner;

        public VoxelEdgeKey(Vector3Int firstCorner, Vector3Int secondCorner)
        {
            if (Compare(firstCorner, secondCorner) <= 0)
            {
                this.firstCorner = firstCorner;
                this.secondCorner = secondCorner;
            }
            else
            {
                this.firstCorner = secondCorner;
                this.secondCorner = firstCorner;
            }
        }

        public Vector3 Center => ((Vector3)firstCorner + (Vector3)secondCorner) * 0.5f;

        public bool Equals(VoxelEdgeKey other)
        {
            return firstCorner == other.firstCorner && secondCorner == other.secondCorner;
        }

        public override bool Equals(object obj)
        {
            return obj is VoxelEdgeKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (firstCorner.GetHashCode() * 397) ^ secondCorner.GetHashCode();
            }
        }

        private static int Compare(Vector3Int first, Vector3Int second)
        {
            if (first.x != second.x)
            {
                return first.x.CompareTo(second.x);
            }

            if (first.y != second.y)
            {
                return first.y.CompareTo(second.y);
            }

            return first.z.CompareTo(second.z);
        }
    }
}