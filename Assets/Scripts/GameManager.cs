using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
using UnityEngine.Pool;

[DisallowMultipleComponent]
public class GameManager : MonoBehaviour
{
    private const PieceType RandomTypeStart = PieceType.Sun;
    private const PieceType RandomTypeEnd = PieceType.PlanetGreen;

    [Header("Settings")]
    [SerializeField] private int maxPieceCount = 30;
    [SerializeField] private int maxCreatePerPeriodCount = 10;
    [SerializeField] private int periodFrame = 10;
    [SerializeField] private float maxDistanceEach = 1.5f;
    [SerializeField] private int destroyMinCount = 3;
    [SerializeField] private int destroyCountForBomb = 5;
    [SerializeField] private float bombRadius = 2;

    [Header("Piece")]
    [SerializeField] private PieceObject[] piecePrefabs;
    [SerializeField] private PieceObject bombPrefab;
    [SerializeField] private Transform piecesActiveParent;
    [SerializeField] private Transform piecesRecycleParent;

    [Header("Generate Pivot")]
    [SerializeField] private Transform generateY;
    [SerializeField] private Transform generateXMin;
    [SerializeField] private Transform generateXMax;

    [Header("Line")]
    [SerializeField] private LineRenderer lineRenderer;

    private readonly List<PieceObject> _activePieces = new();
    private readonly Dictionary<PieceType, Stack<PieceObject>> _recyclePieces = new();

    private readonly List<PieceObject> _currentSelection = new();
    private PieceType _currentPieceType;

    private void Awake()
    {
        for (var i = PieceType.Invalid + 1; i < PieceType.Max; ++i)
        {
            _recyclePieces.Add(i, new());
        }

        CreatePieces(maxPieceCount).Forget();
    }

    private async UniTaskVoid CreatePieces(int count)
    {
        var createdCount = 0;
        for (var i = 0; i < count; ++i)
        {
            var random = Random.Range((int)RandomTypeStart, (int)RandomTypeEnd + 1);
            CreatePiece((PieceType)random);
            ++createdCount;

            if (createdCount >= maxCreatePerPeriodCount)
            {
                await UniTask.DelayFrame(periodFrame, cancellationToken: destroyCancellationToken);
                createdCount = 0;
            }
        }
    }

    private void CreatePiece(PieceType pieceType)
    {
        var stack = _recyclePieces[pieceType];
        if (!stack.TryPop(out var piece))
        {
            var prefab = piecePrefabs[(int)pieceType - 1];
            piece = Instantiate(prefab);
            RegisterEvents(piece);
        }
        piece.transform.SetParent(piecesActiveParent);
        piece.transform.position = RandomCreatePosition();
        _activePieces.Add(piece);
    }

    private void RegisterEvents(PieceObject piece)
    {
        piece.OnSelect.Subscribe(OnSelectPiece).AddTo(this);
        piece.OnEnter.Subscribe(OnAddPiece).AddTo(this);
        piece.OnDecided.Subscribe(OnDecidedPiece).AddTo(this);
    }

    private Vector3 RandomCreatePosition()
    {
        var x = Random.Range(generateXMin.position.x, generateXMax.position.x);
        return new(x, generateY.position.y, 0);
    }

    private void CreateBomb(Vector3 position)
    {
        var stack = _recyclePieces[PieceType.Bomb];
        if (!stack.TryPop(out var bomb))
        {
            bomb = Instantiate(bombPrefab);
            RegisterEvents(bomb);
        }
        bomb.transform.SetParent(piecesActiveParent);
        bomb.transform.position = position;
    }

    private void OnSelectPiece(PieceObject piece)
    {
        _currentSelection.Add(piece);
        piece.SetSelected(true);
        _currentPieceType = piece.PieceType;

        if (piece.PieceType == PieceType.Bomb)
        {
            DrawLineRendererForBomb(piece);
        }
    }

    private void OnAddPiece(PieceObject piece)
    {
        if (piece.PieceType != _currentPieceType || piece.PieceType == PieceType.Bomb)
        {
            return;
        }

        if (piece.IsSelected)
        {
            // Reverse & Is self
            if (_currentSelection.Count >= 2 && _currentSelection[^2] == piece)
            {
                // Remove last one
                var p = _currentSelection[^1];
                p.SetSelected(false);
                _currentSelection.RemoveAt(_currentSelection.Count - 1);
                UpdateLineRenderer();
            }

            return;
        }

        var lastPiece = _currentSelection[^1];
        var sqrDistance = (piece.transform.position - lastPiece.transform.position).sqrMagnitude;
        if (sqrDistance > maxDistanceEach * maxDistanceEach)
        {
            return;
        }

        _currentSelection.Add(piece);
        piece.SetSelected(true);
        UpdateLineRenderer();
    }

    private void OnDecidedPiece(PieceObject piece)
    {
        if (piece.PieceType == PieceType.Bomb)
        {
            OnDecidedBomb(piece);
            return;
        }

        var count = _currentSelection.Count;
        if (count >= destroyMinCount)
        {
            // Recycle
            var stack = _recyclePieces[piece.PieceType];
            foreach (var p in _currentSelection)
            {
                SendPieceToRecycle(stack, p);
            }
            // Create bomb
            if (count >= destroyCountForBomb)
            {
                var lastPiece = _currentSelection[^1];
                CreateBomb(lastPiece.transform.position);
            }
            // Create new
            CreatePieces(count).Forget();
        }
        else
        {
            // Deselect
            foreach (var p in _currentSelection)
            {
                p.SetSelected(false);
            }
        }

        ResetCurrentSelection();
    }

    private void OnDecidedBomb(PieceObject bomb)
    {
        if (bomb.IsBombDetonatable)
        {
            using var _ = ListPool<PieceObject>.Get(out var destroyList);

            // Create destroy list
            foreach (var piece in _activePieces)
            {
                var sqrDistance = (bomb.transform.position - piece.transform.position).sqrMagnitude;
                var maxDistance = bombRadius + piece.Radius;
                if (sqrDistance < maxDistance * maxDistance)
                {
                    destroyList.Add(piece);
                }
            }

            // Actually destroy
            foreach (var piece in destroyList)
            {
                SendPieceToRecycle(piece);
            }

            SendPieceToRecycle(bomb);

            // Create new
            var destroyCount = destroyList.Count;
            if (destroyCount > 0)
            {
                CreatePieces(destroyCount).Forget();
            }
        }
        else
        {
            bomb.SetSelected(false);
        }
        ResetCurrentSelection();
    }

    private void ResetCurrentSelection()
    {
        _currentSelection.Clear();
        _currentPieceType = PieceType.Invalid;
        UpdateLineRenderer();
    }

    private void SendPieceToRecycle(PieceObject piece)
    {
        var stack = _recyclePieces[piece.PieceType];
        SendPieceToRecycle(stack, piece);
    }

    private void SendPieceToRecycle(Stack<PieceObject> stack, PieceObject piece)
    {
        piece.OnRecycle();
        stack.Push(piece);
        piece.transform.SetParent(piecesRecycleParent);
        _activePieces.Remove(piece);
    }

    private void UpdateLineRenderer()
    {
        var count = _currentSelection.Count;
        if (count >= 2)
        {
            lineRenderer.positionCount = count;
            lineRenderer.SetPositions(_currentSelection.Select(p => p.transform.position).ToArray());
            lineRenderer.gameObject.SetActive(true);
        }
        else
        {
            lineRenderer.gameObject.SetActive(false);
        }
    }

    private void DrawLineRendererForBomb(PieceObject bomb)
    {
        const int segment = 36;
        const float step = 360f / segment;

        var centerPosition = bomb.transform.position;
        lineRenderer.positionCount = segment + 1;

        using var _ = ListPool<Vector3>.Get(out var positions);
        float degree = 0;
        for (var i = 0; i < segment; ++i, degree += step)
        {
            var radian = degree * Mathf.Deg2Rad;
            var offset = new Vector3(Mathf.Cos(radian), Mathf.Sin(radian), 0) * bombRadius;
            positions.Add(centerPosition + offset);
        }
        positions.Add(positions[0]); // Loop

        lineRenderer.SetPositions(positions.ToArray());
        lineRenderer.gameObject.SetActive(true);
    }
}
