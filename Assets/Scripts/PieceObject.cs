using R3;
using UnityEngine;

[DisallowMultipleComponent]
public class PieceObject : MonoBehaviour
{
    [SerializeField] private PieceType pieceType;
    public PieceType PieceType => pieceType;

    [SerializeField] private int score;
    public int Score => score;

    [SerializeField] private CircleCollider2D circleCollider2D;
    public float Radius => circleCollider2D.radius * transform.localScale.x;

    [SerializeField] private GameObject selected;

    public bool IsSelected { get; private set; }
    public bool IsBombDetonatable => _isMouseDownThis && !_isMouseExit;

    private bool _isMouseDownThis = false;
    private bool _isMouseExit = false;

    public Observable<PieceObject> OnSelect => _onSelect.AsObservable();
    private readonly Subject<PieceObject> _onSelect = new();

    public Observable<PieceObject> OnEnter => _onEnter.AsObservable();
    private readonly Subject<PieceObject> _onEnter = new();

    public Observable<PieceObject> OnDecided => _onDecided.AsObservable();
    private readonly Subject<PieceObject> _onDecided = new();

    private void Awake()
    {
        SetSelected(false);
    }

    public void SetSelected(bool isSelected)
    {
        IsSelected = isSelected;
        selected.SetActive(isSelected);

        // Also reset self mouse down/exit flag
        if (!isSelected)
        {
            _isMouseDownThis = false;
            _isMouseExit = false;
        }
    }

    public void OnRecycle()
    {
        SetSelected(false);
    }

    private void OnMouseDown()
    {
        _isMouseDownThis = true;
        _onSelect.OnNext(this);
    }

    private void OnMouseEnter()
    {
        // For Bomb
        if (_isMouseDownThis)
        {
            _isMouseExit = false;
        }

        _onEnter.OnNext(this);
    }

    private void OnMouseExit()
    {
        // For Bomb: Only raise flag when self mouse down
        if (_isMouseDownThis)
        {
            _isMouseExit = true;
        }
    }

    private void OnMouseUp()
    {
        _onDecided.OnNext(this);
    }
}
