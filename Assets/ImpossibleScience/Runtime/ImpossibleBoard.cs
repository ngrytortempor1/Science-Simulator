using UnityEngine;
using UnityEngine.UI;

namespace PlanetSurvival.ImpossibleScience
{
    // Placed inside the existing world-space canvas. No camera overlay or input capture.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ImpossibleBoard : MaskableGraphic
    {
        readonly Color32 cyan = new Color32(130, 229, 239, 255), gold = new Color32(255, 191, 119, 255),
            pale = new Color32(217, 236, 244, 255), dark = new Color32(29, 64, 77, 255),
            leaf = new Color32(117, 211, 157, 255), weak = new Color32(117, 150, 170, 255);
        string chapter;
        Reading reading;
        int setting;
        float playedAt;
        bool animate, reducedMotion;
        const float Duration = .32f;
        public void Show(string id, Reading r, int index)
        {
            if (chapter != id || setting != index)
            {
                playedAt = Time.unscaledTime;
                animate = !reducedMotion;
            }
            chapter = id; reading = r; setting = index; SetVerticesDirty();
        }
        public void SetReducedMotion(bool reduced)
        {
            reducedMotion = reduced;
            if (reduced) animate = false;
            SetVerticesDirty();
        }
        void Update()
        {
            if (!animate) return;
            if (Time.unscaledTime - playedAt >= Duration) animate = false;
            SetVerticesDirty();
        }

        Vector2 Point(float x, float y) => new Vector2(Mathf.Lerp(rectTransform.rect.xMin, rectTransform.rect.xMax, x),
            Mathf.Lerp(rectTransform.rect.yMin, rectTransform.rect.yMax, y));
        void Quad(VertexHelper v, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color32 c)
        {
            int a = v.currentVertCount;
            v.AddVert(p0, c, Vector2.zero); v.AddVert(p1, c, Vector2.zero);
            v.AddVert(p2, c, Vector2.zero); v.AddVert(p3, c, Vector2.zero);
            v.AddTriangle(a, a+1, a+2); v.AddTriangle(a+2, a+3, a);
        }
        void Bar(VertexHelper v, float x, float y, float w, float h, Color32 c) =>
            Quad(v, Point(x,y), Point(x+w,y), Point(x+w,y+h), Point(x,y+h), c);
        void Line(VertexHelper v, Vector2 a, Vector2 b, Color32 c, float w = 3)
        {
            Vector2 d = b-a; if(d.sqrMagnitude < .01f) return;
            Vector2 p = new Vector2(-d.y,d.x).normalized*w*.5f;
            Quad(v,a-p,b-p,b+p,a+p,c);
        }
        void Segment(VertexHelper v, float ax,float ay,float bx,float by,Color32 c,float width=3) =>
            Line(v,Point(ax,ay),Point(bx,by),c,width);
        void Disc(VertexHelper v,Vector2 p,float r,Color32 c)
        {
            const int n=20; int a=v.currentVertCount; v.AddVert(p,c,Vector2.zero);
            for(int i=0;i<n;i++){
                float t=2*Mathf.PI*i/n;
                v.AddVert(p+new Vector2(Mathf.Cos(t),Mathf.Sin(t))*r,c,Vector2.zero);
            }
            for(int i=0;i<n;i++)v.AddTriangle(a,a+1+i,a+1+(i+1)%n);
        }
        void Dot(VertexHelper v,float x,float y,float fraction,Color32 c) =>
            Disc(v,Point(x,y),Mathf.Max(1,rectTransform.rect.height*fraction),c);
        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();
            Bar(v,0,0,1,1,new Color32(7,27,37,250));
            for(int i=1;i<8;i++)Segment(v,i*.125f,.12f,i*.125f,.88f,dark,1);
            for(int i=1;i<4;i++)Segment(v,.05f,i*.25f,.95f,i*.25f,dark,1);
            float t = animate ? Mathf.Clamp01((Time.unscaledTime - playedAt) / Duration) : 1;
            float a=reading.A,b=reading.B;
            switch(chapter)
            {
                case "s1-1":
                    var center=Point(.49f,.26f);float len=rectTransform.rect.height*.59f;
                    float r=a*Mathf.Deg2Rad;
                    Segment(v,.22f,.26f,.76f,.26f,pale,4); Line(v,center,center+Vector2.up*len,weak,1);
                    Line(v,center+new Vector2(-Mathf.Sin(r),Mathf.Cos(r))*len,center,gold,4);
                    var reflected = new Vector2(Mathf.Sin(r),Mathf.Cos(r))*len;
                    Line(v,center,center+reflected*t,cyan,4);
                    // Fixed target: it lights when the 50-degree ray reaches its endpoint.
                    const float targetAngle = 50f*Mathf.Deg2Rad;
                    var target = center+new Vector2(Mathf.Sin(targetAngle),Mathf.Cos(targetAngle))*len;
                    Disc(v,target,rectTransform.rect.height*.065f,setting==2&&t>=1f?gold:weak);
                    break;
                case "s1-2":
                    Bar(v,.27f,.10f,.46f,.24f,cyan);
                    Bar(v,.27f,.65f,.46f*Mathf.Clamp01(a/110f),.045f,pale);
                    Bar(v,.27f,.55f,.46f*Mathf.Clamp01(b/110f),.045f,gold);
                    if(a<b)for(int i=0;i<7;i++)Dot(v,.31f+i*.059f,.22f+t*(.15f+i%3*.09f),.025f,cyan);
                    break;
                case "s1-3": case "s1-6": case "s1-7":
                    Segment(v,.19f,.26f,.81f,.26f,weak); Segment(v,.19f,.26f,.19f,.76f,weak);
                    Segment(v,.81f,.26f,.81f,.76f,weak); Segment(v,.19f,.76f,.81f,.76f,weak);
                    if(chapter=="s1-3"&&setting==1)Segment(v,.19f,.50f,.81f,.50f,pale);
                    if(chapter=="s1-3"&&a==0)Bar(v,.46f,.71f,.08f,.1f,dark);
                    int p=chapter=="s1-7"?(int)(a/9f):reading.Visual;
                    for(int i=0;i<p;i++)Dot(v,.24f+.12f*i+.08f*t,.76f,.032f,gold);
                    if(chapter=="s1-6"&&b>0)Dot(v,.81f,.49f,.06f,cyan);
                    Dot(v,.81f,.26f,.08f,(chapter=="s1-7"?b==0:a>0)?gold:weak);
                    break;
                case "s1-4":
                    for(int row=0;row<3;row++){
                        int n=row==0?4-reading.Visual:row==1?8-2*reading.Visual:2*reading.Visual;
                        for(int i=0;i<n;i++){
                            float x=.17f+i*.092f,y=.71f-row*.21f;
                            Segment(v,x-.021f,y,x+.021f,y,weak);
                            Dot(v,x-.021f,y,.022f,row==0?gold:cyan);
                            if(row==2)Dot(v,x,y,.022f,gold);
                            Dot(v,x+.021f,y,.022f,row==0?gold:cyan);
                        }
                    }
                    break;
                case "s1-5":
                    Segment(v,.28f,.20f,.72f,.20f,weak,5);
                    float fall=a==0?0:Mathf.Clamp01(t*t*a/1.62f);
                    float ballRadius=Mathf.Max(1f,rectTransform.rect.height*.08f);
                    var restingCenter=Point(.5f,.20f)+Vector2.up*(ballRadius+2.5f);
                    Disc(v,Vector2.Lerp(Point(.5f,.82f),restingCenter,fall),ballRadius,gold);
                    break;
                case "s2-1":
                    for(int i=0;i<5;i++){
                        float x=.13f+.18f*i;
                        bool yes=LifeMissions.Matches(setting,i); Color32 ink=yes?leaf:weak;
                        Bar(v,x-.073f,.22f,.146f,.55f,dark);
                        Dot(v,x,.47f,.042f,ink);
                        if(i<4){
                            float width=i==0?.05f:i==1?.064f:.052f;
                            Segment(v,x-width,.54f+(i%2)*.09f,x,.44f,ink,5);
                            Segment(v,x+width,.54f+(i%2)*.09f,x,.44f,ink,5);
                        } else for(int j=0;j<4;j++){
                            Segment(v,x-.048f,.34f+.05f*j,x,.46f,ink);
                            Segment(v,x+.048f,.34f+.05f*j,x,.46f,ink);
                        }
                        if(yes){Segment(v,x-.021f,.69f,x-.008f,.62f,leaf);Segment(v,x-.008f,.62f,x+.024f,.72f,leaf);}
                        else Segment(v,x-.024f,.65f,x+.024f,.65f,weak);
                    }
                    break;
                case "s2-2":
                    for(int i=0;i<5;i++)Bar(v,.13f,.76f-i*.13f,.74f,.1f,i==2?pale:i%2==0?weak:dark);
                    Segment(v,.09f,.81f-reading.Visual*.13f,.91f,.81f-reading.Visual*.13f,gold,4);
                    break;
                case "s2-3":
                    Bar(v,.16f,.44f,.68f,.12f,leaf);
                    for(int i=0;i<2;i++)Dot(v,.42f+i*.16f,.56f,.03f,dark);
                    for(int i=0;i<8;i++)Dot(v,.205f+i*.084f,.44f,.03f,dark);
                    if(a==0)Bar(v,.16f,.57f,.68f,.04f,gold);
                    else for(int i=0;i<2;i++)Dot(v,.42f+i*.16f,.60f+t*.18f,.028f,cyan);
                    if(b==0)Bar(v,.16f,.39f,.68f,.04f,gold);
                    else for(int i=0;i<8;i++)Dot(v,.205f+i*.084f,.37f-t*.16f,.028f,cyan);
                    break;
                case "s2-4":
                    float cloud=.18f+.65f*a/3000f;
                    Segment(v,.29f,.12f,.29f,cloud,cyan,4);
                    for(int i=0;i<6;i++)Dot(v,.37f+i*.056f,cloud+.05f*(i%2),.083f,pale);
                    break;
                case "s2-5":
                    for(int i=0;i<4;i++){
                        float x=.26f+i*.16f; Bar(v,x-.065f,.27f,.13f,.45f,dark);
                        if(LifeMissions.SeedPair(setting,i)=="rr"){
                            for(int j=0;j<6;j++)Dot(v,x+Mathf.Cos(j*Mathf.PI/3)*.013f,.5f+Mathf.Sin(j*Mathf.PI/3)*.055f,.048f,leaf);
                        }else Dot(v,x,.5f,.105f,leaf);
                    }
                    break;
                case "s2-6":
                    float angle=setting*Mathf.PI/4f;
                    var world=Point(.33f,.49f); float radius=rectTransform.rect.height*.33f;
                    for(int i=0;i<24;i++){
                        float l=i*Mathf.PI/12,h=(i+1)*Mathf.PI/12;
                        Line(v,world+new Vector2(Mathf.Cos(l),Mathf.Sin(l))*radius,
                            world+new Vector2(Mathf.Cos(h),Mathf.Sin(h))*radius,weak,2);
                    }
                    Disc(v,world,radius*.24f,cyan);
                    Disc(v,world+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius,radius*.11f,pale);
                    Dot(v,.55f,.49f,.075f,gold);
                    var disk=Point(.77f,.50f); float rad=rectTransform.rect.height*.33f;
                    Disc(v,disk,rad,dark);
                    if(a>0)for(int i=-18;i<=18;i++){
                        float y=i/19f; float wide=Mathf.Sqrt(1-y*y)*rad;
                        Line(v,disk+new Vector2(wide*(1-a*.02f),y*rad),
                               disk+new Vector2(wide,y*rad),pale,rad/19f);
                    }
                    break;
                case "s2-7":
                    for(int i=0;i<5;i++)Bar(v,.16f+i*.075f,.22f,.055f,.18f+(i%3)*.09f,weak);
                    Bar(v,.68f,.18f,.17f,.64f,dark);
                    if(a>0)Bar(v,.13f,.16f,.42f,.36f*Mathf.Clamp01(a/3)*t,cyan);
                    if(b>0)Bar(v,.68f,.18f,.17f,.64f*Mathf.Clamp01(b/4)*t,cyan);
                    break;
            }
        }
    }
}
