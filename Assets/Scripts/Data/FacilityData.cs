using UnityEngine;

namespace MyFreshMushroom
{
    public enum FacilityKind { CultivationShelf, SpawnWorkbench }

    [CreateAssetMenu(menuName = "My Fresh Mushroom/Facility", fileName = "Facility")]
    public sealed class FacilityData : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField, TextArea(1, 2)] private string description;
        [SerializeField] private FacilityKind kind;
        [SerializeField, Tooltip("점유 칸 수: X는 왼쪽 위, Y는 오른쪽 위 방향")]
        private Vector2Int footprint = new Vector2Int(2, 2);
        [SerializeField] private MushroomData supportedMushroom;
        [SerializeField] private Sprite sprite;
        [SerializeField, Tooltip("선택 사항. 스프라이트 좌하단 (0,0)부터 우상단 (1,1)까지의 물 착지선입니다. 점이 2개 미만이면 외곽선을 사용합니다.")]
        private Vector2[] wateringSurface;
        internal Vector2[] WateringSurface => wateringSurface;
        [SerializeField, Min(0)] private int constructionCost;

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public FacilityKind Kind => kind;
        public Vector2Int Footprint => footprint;
        public MushroomData SupportedMushroom => supportedMushroom;
        public Sprite Sprite => sprite;
        public int ConstructionCost => constructionCost;

        public Vector2Int GetFootprint(bool flipped) => flipped ? new Vector2Int(footprint.y, footprint.x) : footprint;
    }
}
