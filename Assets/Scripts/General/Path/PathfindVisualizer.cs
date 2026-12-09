using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PathfindVisualizer : MonoBehaviour
{
    private enum PathfindingMethod { BFS, Dijkstra, GreedyBFS, AStar }

    [SerializeField] private Graph _graph;
    [SerializeField] private Agent _agent;
    [SerializeField] private Camera _camera;
    [SerializeField] private PathfindingMethod _currentPathfindingMethod;
    [SerializeField] private Pathfinding.HeuristicMethod _currentHeuristicMethod;
    [SerializeField] private float _stepDelay = 0.1f;
    [SerializeField] private float _pathStepDelay = 0.01f;
    [SerializeField, Min(1)] private int _paintBatchSize = 10;

    private Node _startNode;
    private Node _endNode;
    private Coroutine _paintRoutine;
    private WaitForSeconds _stepWait;
    private WaitForSeconds _pathWait;

    private void Update()
    {
        if (Input.GetMouseButtonDown(0)) HandleClick(leftClick: true);
        if (Input.GetMouseButtonDown(1)) HandleClick(leftClick: false);
        if (Input.GetKeyDown(KeyCode.Space)) ExecutePathfindVisualizer();
    }

    private void HandleClick(bool leftClick)
    {
        if (_graph == null) return;

        Camera cam = _camera != null ? _camera : Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Plane gridPlane = new(Vector3.up, _graph.transform.position);
        if (!gridPlane.Raycast(ray, out float distance)) return;

        Vector3 worldPoint = ray.GetPoint(distance);
        if (!_graph.IsWorldPositionInsideGrid(worldPoint)) return;

        Node node = _graph.GetClosestNode(worldPoint, excludeBlocked: true);
        if (node == null) return;

        if (leftClick) NodeClicked(node);
        else NodeRightClicked(node);
    }

    public void NodeClicked(Node node)
    {
        _startNode = HandleNodeClicked(node, _startNode);
        if (_startNode != null)
        {
            _startNode.ChangeColor(Color.green);
            if (_startNode == _endNode) _endNode = null;
        }
    }

    public void NodeRightClicked(Node node)
    {
        _endNode = HandleNodeClicked(node, _endNode);
        if (_endNode != null)
        {
            _endNode.ChangeColor(Color.red);
            if (_startNode == _endNode) _startNode = null;
        }
    }

    private Node HandleNodeClicked(Node node, Node current)
    {
        if (current != null)
        {
            current.ChangeColor(Color.white);
            if (current == node) return null;
        }
        return node;
    }

    private void ExecutePathfindVisualizer()
    {
        if (_startNode == null || _endNode == null) return;

        List<Node> visited = new();
        List<Node> path = _currentPathfindingMethod switch
        {
            PathfindingMethod.BFS       => Pathfinding.BreadthFirstSearch(_startNode, _endNode, visited),
            PathfindingMethod.Dijkstra  => Pathfinding.Dijkstra(_startNode, _endNode, visited),
            PathfindingMethod.GreedyBFS => Pathfinding.GreedyBFS(_startNode, _endNode, _currentHeuristicMethod, visited),
            PathfindingMethod.AStar     => Pathfinding.AStar(_startNode, _endNode, _currentHeuristicMethod, visited), _ => new()
        };

        LogResult(visited, path);

        foreach (Node item in _graph.GetAllGridNodes)
        {
            if (item == _startNode || item == _endNode) continue;
            item.ChangeColor(Color.white);
        }

        if (_paintRoutine != null) StopCoroutine(_paintRoutine);

        _stepWait = new WaitForSeconds(Mathf.Max(0f, _stepDelay));
        _pathWait = new WaitForSeconds(Mathf.Max(0f, _pathStepDelay));
        _paintRoutine = StartCoroutine(PaintSearch(visited, path));
    }

    private void ExecuteAgent(List<Node> path)
    {
        if (_agent == null || _startNode == null || path == null || path.Count == 0) return;

        _agent.Reposition(_startNode);
        _agent.WalkAlongPath(path);
    }

    private void LogResult(List<Node> visited, List<Node> path)
    {
        int pathCost = 0;
        for (int i = 1; i < path.Count; i++)
        pathCost += path[i].Cost;

        Debug.Log($"{_currentPathfindingMethod} | Nodos explorados: {visited.Count} | Pasos del camino: {Mathf.Max(path.Count - 1, 0)} | Costo del camino: {pathCost}");
    }

    private IEnumerator PaintSearch(List<Node> visited, List<Node> path)
    {
        PaintStartAndEnd();

        int batchSize = Mathf.Max(1, _paintBatchSize);
        for (int i = 0; i < visited.Count; i += batchSize)
        {
            int end = Mathf.Min(i + batchSize, visited.Count);

            for (int j = i; j < end; j++)
            {
                Node node = visited[j];
                if (node == null || node == _startNode || node == _endNode) continue;
                node.ChangeColor(Color.blue);
            }

            yield return _stepWait;

            for (int j = i; j < end; j++)
            {
                Node node = visited[j];
                if (node == null || node == _startNode || node == _endNode) continue;
                node.ChangeColor(Color.gray);
            }
        }

        for (int i = 0; i < path.Count; i++)
        {
            if (path[i] == null) continue;
            path[i].ChangeColor(Color.Lerp(Color.green, Color.red, (float)i / path.Count));
            yield return _pathWait;
        }

        PaintStartAndEnd();
        ExecuteAgent(path);
        _paintRoutine = null;
    }

    private void PaintStartAndEnd()
    {
        if (_startNode != null) _startNode.ChangeColor(Color.green);
        if (_endNode != null) _endNode.ChangeColor(Color.red);
    }

    private void OnValidate()
    {
        if (_graph == null) _graph = FindAnyObjectByType<Graph>();
        if (_agent == null) _agent = FindAnyObjectByType<Agent>();
        if (_camera == null) _camera = Camera.main;
        _paintBatchSize = Mathf.Max(1, _paintBatchSize);
    }
}
