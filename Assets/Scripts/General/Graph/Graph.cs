using System;
using System.Collections.Generic;
using UnityEngine;

public class Graph : MonoBehaviour
{
    public static Graph _current { get; private set; }

    [Header("Grid configuration")]
    [SerializeField] private Node _nodePrefab;
    [SerializeField] private int _gridWidth = 10;
    [SerializeField] private int _gridHeight = 10;
    [SerializeField] private float _nodeOffset = 1f;
    [SerializeField] private bool _allowDiagonalMovement = false;

    [Header("Obstacle layer mask")]
    [SerializeField] private LayerMask _obstacleLayerMask;

    [Header("Zone layer masks")]
    [SerializeField] private LayerMask _floorLayerMask;
    [SerializeField] private LayerMask _startLayerMask;
    [SerializeField] private LayerMask _endLayerMask;
    [SerializeField] private LayerMask _safeZoneLayerMask;
    [SerializeField] private float _zoneCheckRadius = 0.45f;

    public event Action<Node, bool> OnNodeBlockedStateChanged;

    private Node[,] _grid;
    private readonly List<Node> _subscribedNodes = new();
    private readonly Dictionary<Node, Action<Node, bool>> _blockedHandlers = new();
    private readonly Dictionary<ZoneType, List<Node>> _zoneCache = new();
    private bool _zoneCacheDirty = true;

    private static readonly Vector2Int[] CardinalDirections =
    {
        Vector2Int.up,
        Vector2Int.down,
        Vector2Int.left,
        Vector2Int.right
    };

    private static readonly Vector2Int[] DiagonalDirections =
    {
        new(1, 1),
        new(1, -1),
        new(-1, 1),
        new(-1, -1)
    };

    public int Width => _gridWidth;
    public int Height => _gridHeight;
    public float NodeOffset => _nodeOffset;
    public IReadOnlyList<Node> GetAllGridNodes => _subscribedNodes;

    private void Awake()
    {
        _current = this;
        GenerateGrid();
    }

    private void OnDestroy()
    {
        if (_current == this) _current = null;
        UnsubscribeAllNodes();
        _zoneCache.Clear();
    }

    public void GenerateGrid()
    {
        UnsubscribeAllNodes();
        ClearExistingChildren();
        _zoneCacheDirty = true;

        if (_nodePrefab == null || _gridWidth <= 0 || _gridHeight <= 0) return;

        _grid = new Node[_gridWidth, _gridHeight];
        for (int x = 0; x < _gridWidth; x++)
        {
            for (int y = 0; y < _gridHeight; y++)
            {
                Vector3 worldPos = transform.position + new Vector3(x * _nodeOffset, 0f, y * _nodeOffset);
                Node node = Instantiate(_nodePrefab, worldPos, Quaternion.identity, transform);
                node.name = $"Node_{x}_{y}";
                node.Setup(new Vector2Int(x, y), _obstacleLayerMask);
                node.DetectZone(_floorLayerMask, _startLayerMask, _endLayerMask, _safeZoneLayerMask, _zoneCheckRadius);

                Action<Node, bool> handler = (n, isBlocked) => HandleNodeBlockedChanged(n, isBlocked);
                node.OnBlockedChanged += handler;
                _blockedHandlers[node] = handler;

                _subscribedNodes.Add(node);
                _grid[x, y] = node;
            }
        }
    }

    public void RefreshAllZones()
    {
        if (_grid == null) return;

        for (int x = 0; x < _gridWidth; x++)
        {
            for (int y = 0; y < _gridHeight; y++)
            {
                Node node = _grid[x, y];
                if (node != null)
                {
                    node.CheckForObstacles();
                    node.DetectZone(_floorLayerMask, _startLayerMask, _endLayerMask, _safeZoneLayerMask, _zoneCheckRadius);
                }
            }
        }

        _zoneCacheDirty = true;
    }

    public Node GetNode(int x, int y)
    {
        if (_grid == null || x < 0 || x >= _gridWidth || y < 0 || y >= _gridHeight) return null;

        return _grid[x, y];
    }

    public bool IsWorldPositionInsideGrid(Vector3 worldPosition, float margin = 0.5f)
    {
        if (_grid == null) return false;

        float offset = Mathf.Max(0.0001f, _nodeOffset);
        Vector3 local = worldPosition - transform.position;
        float maxX = (_gridWidth - 1) * offset;
        float maxZ = (_gridHeight - 1) * offset;
        float halfNode = offset * margin;

        return local.x >= -halfNode && local.x <= maxX + halfNode &&
               local.z >= -halfNode && local.z <= maxZ + halfNode;
    }

    public Node GetClosestNode(Vector3 worldPosition, bool excludeBlocked = true) =>
    GetClosestNode(worldPosition, excludeBlocked, null);

    public Node GetClosestNode(Vector3 worldPosition, bool excludeBlocked, ZoneType? excludedZone)
    {
        if (_grid == null) return null;

        float offset = Mathf.Max(0.0001f, _nodeOffset);
        Vector3 local = worldPosition - transform.position;
        int centerX = Mathf.Clamp(Mathf.RoundToInt(local.x / offset), 0, _gridWidth - 1);
        int centerY = Mathf.Clamp(Mathf.RoundToInt(local.z / offset), 0, _gridHeight - 1);

        Node center = _grid[centerX, centerY];
        if (IsValidClosestNode(center, excludeBlocked, excludedZone)) return center;

        int maxRadius = Mathf.Max(_gridWidth, _gridHeight);
        for (int radius = 1; radius < maxRadius; radius++)
        {
            Node best = null;
            float bestDistSqr = float.MaxValue;

            int minX = Mathf.Max(0, centerX - radius);
            int maxX = Mathf.Min(_gridWidth - 1, centerX + radius);
            int minY = Mathf.Max(0, centerY - radius);
            int maxY = Mathf.Min(_gridHeight - 1, centerY + radius);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (Mathf.Abs(x - centerX) != radius && Mathf.Abs(y - centerY) != radius) continue;

                    Node candidate = _grid[x, y];
                    if (!IsValidClosestNode(candidate, excludeBlocked, excludedZone)) continue;

                    float distSqr = (candidate.transform.position - worldPosition).sqrMagnitude;
                    if (distSqr < bestDistSqr)
                    {
                        bestDistSqr = distSqr;
                        best = candidate;
                    }
                }
            }

            if (best != null) return best;
        }

        return null;
    }

    private static bool IsValidClosestNode(Node node, bool excludeBlocked, ZoneType? excludedZone)
    {
        if (node == null) return false;
        if (excludeBlocked && node.Blocked) return false;
        if (excludedZone.HasValue && node.Zone == excludedZone.Value) return false;
        return true;
    }

    public List<Node> GetNodesByZone(ZoneType zone, bool excludeBlocked = true)
    {
        List<Node> matchingNodes = new();
        if (_grid == null || zone == ZoneType.None) return matchingNodes;

        EnsureZoneCache();

        if (!_zoneCache.TryGetValue(zone, out List<Node> cached)) return matchingNodes;

        for (int i = 0; i < cached.Count; i++)
        {
            Node node = cached[i];
            if (node == null) continue;
            if (excludeBlocked && node.Blocked) continue;

            matchingNodes.Add(node);
        }

        return matchingNodes;
    }

    private void EnsureZoneCache()
    {
        if (!_zoneCacheDirty) return;
        _zoneCacheDirty = false;

        foreach (List<Node> list in _zoneCache.Values) list.Clear();

        if (_grid == null) return;

        for (int x = 0; x < _gridWidth; x++)
        {
            for (int y = 0; y < _gridHeight; y++)
            {
                Node node = _grid[x, y];
                if (node == null || node.Blocked) continue;

                ZoneType zone = node.Zone;
                if (zone == ZoneType.None) continue;
                if (!_zoneCache.TryGetValue(zone, out List<Node> list))
                {
                    list = new List<Node>();
                    _zoneCache[zone] = list;
                }

                list.Add(node);
            }
        }
    }

    public List<Node> GetNodesInLayer(LayerMask zoneLayerMask, bool excludeBlocked = true)
    {
        List<Node> matchingNodes = new();
        if (_grid == null || zoneLayerMask.value == 0) return matchingNodes;

        for (int x = 0; x < _gridWidth; x++)
        {
            for (int y = 0; y < _gridHeight; y++)
            {
                Node node = _grid[x, y];

                if (node == null) continue;
                if (excludeBlocked && node.Blocked) continue;
                if (node.IsInZone(zoneLayerMask, _zoneCheckRadius)) matchingNodes.Add(node);
            }
        }

        return matchingNodes;
    }

    public List<Node> GetNeighbors(Node node, bool includeBlocked = false) => GetNeighbours(node, includeBlocked);
    public List<Node> GetNeighbours(Node node, bool includeBlocked = false)
    {
        List<Node> neighbours = new();
        FillNeighbours(node, neighbours, includeBlocked);
        return neighbours;
    }

    public void FillNeighbours(Node node, List<Node> neighbours, bool includeBlocked = false)
    {
        neighbours.Clear();
        if (_grid == null || node == null) return;

        int baseX = node.GridPosition.x;
        int baseY = node.GridPosition.y;

        foreach (Vector2Int dir in CardinalDirections)
        {
            Node candidate = GetNode(baseX + dir.x, baseY + dir.y);
            if (candidate != null && (includeBlocked || !candidate.Blocked)) neighbours.Add(candidate);
        }

        if (!_allowDiagonalMovement) return;

        foreach (Vector2Int dir in DiagonalDirections)
        {
            Node candidate = GetNode(baseX + dir.x, baseY + dir.y);
            if (candidate == null || (!includeBlocked && candidate.Blocked)) continue;

            Node horiz = GetNode(baseX + dir.x, baseY);
            Node vert = GetNode(baseX, baseY + dir.y);
            bool horizBlocked = horiz == null || horiz.Blocked;
            bool vertBlocked = vert == null || vert.Blocked;

            if (includeBlocked || (!horizBlocked && !vertBlocked)) neighbours.Add(candidate);
        }
    }

    public void ResetAllNodes()
    {
        if (_grid == null) return;

        for (int x = 0; x < _gridWidth; x++)
        {
            for (int y = 0; y < _gridHeight; y++)
            {
                _grid[x, y]?.ResetPathfindingData();
            }
        }
    }

    private void HandleNodeBlockedChanged(Node node, bool isBlocked)
    {
        _zoneCacheDirty = true;
        OnNodeBlockedStateChanged?.Invoke(node, isBlocked);
    }

    private void UnsubscribeAllNodes()
    {
        foreach (Node node in _subscribedNodes)
        {
            if (node != null && _blockedHandlers.TryGetValue(node, out var handler))
            {
                node.OnBlockedChanged -= handler;
            }
        }

        _blockedHandlers.Clear();
        _subscribedNodes.Clear();
    }

    private void ClearExistingChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);

            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }
    }
}