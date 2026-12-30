// NocturneShader の影用ライトの印。アップロード時に NSPlugin が読んで番号などを入れる。
// このコンポーネント自体はアップロードされない（IEditorOnly）。ライトと位置の追従はアップロードされる。
using System.Collections.Generic;
using UnityEngine;

namespace HoujiSayu.HSLab.NS
{
    [DisallowMultipleComponent]
    [AddComponentMenu("")]      // 手で足すのではなく、メニューの「影用ライトを付ける」で置く
    public class ShadowLight : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        public Light target;
        // Expression Menu のページ（Modular Avatar の部品）
        public GameObject menu;
        // アバター ID がまだ無いときに使う番号（置いたときに 1 回だけ決める）
        [HideInInspector] public int spareNumber;
        // 移行ボタンで差し替えたマテリアル（同じ順番で、元と変換後）。元に戻すときと、アニメーションの中の差し替えに使う
        [HideInInspector] public List<Material> originals = new List<Material>(), converted = new List<Material>();
    }
}
