using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>Projects the original gemstone mesh into an unlit overlay icon using its asset colour.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EndingGemIcon : MaskableGraphic
    {
        public Mesh SourceMesh;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(SourceMesh==null) return;
            var rotation=Quaternion.Euler(12,30,0);
            var vertices=SourceMesh.vertices.Select(v=>rotation*v).ToArray();
            var triangles=SourceMesh.triangles;
            float minX=vertices.Min(v=>v.x),maxX=vertices.Max(v=>v.x),minY=vertices.Min(v=>v.y),maxY=vertices.Max(v=>v.y);
            var rect=rectTransform.rect;
            float scale=Mathf.Min(rect.width/(maxX-minX),rect.height/(maxY-minY))*.85f;
            Vector2 center=new Vector2((minX+maxX)/2,(minY+maxY)/2);
            foreach(int t in Enumerable.Range(0,triangles.Length/3).OrderByDescending(i=>(vertices[triangles[i*3]].z+vertices[triangles[i*3+1]].z+vertices[triangles[i*3+2]].z)/3))
            {
                Vector3 a=vertices[triangles[t*3]],b=vertices[triangles[t*3+1]],c=vertices[triangles[t*3+2]];
                var normal=Vector3.Cross(b-a,c-a).normalized;
                float light=.7f+.3f*Mathf.Abs(Vector3.Dot(normal,new Vector3(-.3f,.7f,-1).normalized));
                Color tint=new Color(color.r*light,color.g*light,color.b*light,color.a);
                int at=vh.currentVertCount;
                foreach(var v in new[]{a,b,c})
                {Vector2 point=rect.center+(new Vector2(v.x,v.y)-center)*scale;vh.AddVert(point,tint,Vector2.zero);}
                vh.AddTriangle(at,at+1,at+2);
            }
        }
    }
}
