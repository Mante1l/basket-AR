using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

namespace Basket.FloorAR
{
    public sealed class BasketCourt : MonoBehaviour
    {
        const float BallRadius=.11f, TargetRimDiameter=.51f;
        Camera eye;
        BasketARGame source;
        Mesh ballMesh;
        Material ballMaterial;
        Rigidbody ball;
        Transform rim;
        PhysicsMaterial ballContact;
        ParticleSystem[] bursts;
        readonly List<Material> owned=new List<Material>();
        bool flying, scored;
        float lastLaunch, scoredAt=-20;
        Vector3 lastLocal;
        public bool CanThrow => !flying;
        public int Score { get; private set; }
        public bool HasThrown { get; private set; }
        public bool ScoreFlash => Time.time-scoredAt<1f;
        public Vector3 RimWorld => rim.position;

        public static BasketCourt Create(BasketARGame source,Camera eye)
        {
            if(!source.hoopMesh || !source.netMesh || !source.ballMesh || !source.ballMaterial)
                throw new System.InvalidOperationException("BasketAR: one or more serialized art references are missing");
            var root=new GameObject("Anchored basket");
            try
            {
                var court=root.AddComponent<BasketCourt>();court.source=source;court.eye=eye;
                court.ballMesh=source.ballMesh;court.ballMaterial=source.ballMaterial;court.Build();
                return court;
            }
            catch {Destroy(root);throw;}
        }

        public static Material MakeMaterial(Material template,Color color)
        {
            // Template keeps the URP shader referenced in the build. Never touch the imported material.
            var mat=new Material(template);
            mat.SetTexture("_BaseMap",null);mat.SetTexture("_BumpMap",null);mat.DisableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap",null);mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetColor("_BaseColor",color);mat.SetFloat("_Metallic",0);mat.SetFloat("_Smoothness",.27f);
            return mat;
        }
        Material Tint(Color c){var m=MakeMaterial(ballMaterial,c);owned.Add(m);return m;}
        static Transform Child(string name,Transform p)
        {var t=new GameObject(name).transform;t.SetParent(p,false);return t;}
        static MeshRenderer Art(string name,Transform p,Mesh mesh,params Material[] mats)
        {
            var t=Child(name,p); t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterials=mats;return r;
        }

        void Build()
        {
            // Ring + net use the vendor's exact example-scene hierarchy, offset and yaw.
            // Start unrotated at world origin to derive real mesh bounds independently of anchor yaw.
            var parts=Child("Hoop artwork",transform);
            var metal=Tint(Color.white);metal.SetTexture("_BaseMap",source.hoopAlbedo);
            var glass=Tint(new Color(.65f,.91f,.96f,.29f));
            glass.SetFloat("_Surface",1);glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);glass.SetFloat("_ZWrite",0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.SetOverrideTag("RenderType","Transparent");
            glass.renderQueue=(int)RenderQueue.Transparent;
            var ring=Art("Board, rim and stand",parts,source.hoopMesh,metal,glass);
            var net=Art("Woven net",ring.transform,source.netMesh,Tint(new Color(.94f,.91f,.83f)));
            net.transform.localPosition=new Vector3(-1.927f,2.414f,-.01f);
            net.transform.localRotation=new Quaternion(0,-.72728974f,0,.68633056f);
            // Renderer.bounds would overestimate a rotated box; determine local max width
            // from the imported mesh itself, then align the woven net to the scoreboard.
            var mb=source.netMesh.bounds;
            float width=Mathf.Max(mb.size.x,mb.size.z);
            if(width<.0001f) throw new System.InvalidOperationException("BasketAR: net bounds are empty.");
            parts.localScale=Vector3.one*(TargetRimDiameter/width);
            parts.localRotation=Quaternion.Euler(0,-90,0);
            float minY=ring.bounds.min.y;
            parts.localPosition-=Vector3.up*minY;
            var top=net.transform.TransformPoint(mb.center+Vector3.up*mb.extents.y);
            // Make the placement mark correspond to the stand base, not the rim's front edge.
            rim=Child("Basket mouth (downward crossing)",transform);rim.position=top;
            var collision=ring.gameObject.AddComponent<MeshCollider>();
            collision.sharedMesh=source.hoopMesh;
            var floor=Child("Ground contact",transform);
            floor.localPosition=new Vector3(0,-.03f,0);
            var ground=floor.gameObject.AddComponent<BoxCollider>();ground.size=new Vector3(12,.06f,12);
            bursts=new ParticleSystem[3]; Color[] colors={new Color(1f,.42f,.08f),new Color(.14f,.88f,.78f),new Color(1f,.88f,.36f)};
            for(int i=0;i<bursts.Length;i++) bursts[i]=Burst(colors[i],i);
            CreateBall();
        }
        ParticleSystem Burst(Color c,int i)
        {
            var host=Child("Score sparkle "+i,transform);
            host.position=rim.position+Vector3.forward*.42f+Vector3.up*.25f+Vector3.right*((i-1)*.25f);
            var ps=host.gameObject.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var m=ps.main;m.playOnAwake=false;m.loop=false;m.duration=1.4f;m.startLifetime=new ParticleSystem.MinMaxCurve(.48f,1.05f);
            m.startSpeed=new ParticleSystem.MinMaxCurve(.65f,1.7f);m.startSize=new ParticleSystem.MinMaxCurve(.012f,.026f);
            m.gravityModifier=.24f;m.simulationSpace=ParticleSystemSimulationSpace.World;m.maxParticles=34;
            var em=ps.emission;em.enabled=true;em.rateOverTime=0;
            var sh=ps.shape;sh.shapeType=ParticleSystemShapeType.Sphere;sh.radius=.035f;
            var r=ps.GetComponent<ParticleSystemRenderer>();r.renderMode=ParticleSystemRenderMode.Billboard;
            r.sharedMaterial=Tint(c);r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            return ps;
        }

        void CreateBall()
        {
            var t=Child("Basketball",transform);
            // Once launched the physics body must be independent of AR tracking corrections.
            ball=t.gameObject.AddComponent<Rigidbody>(); ball.mass=.59f;ball.isKinematic=true;
            ball.interpolation=RigidbodyInterpolation.Interpolate;
            var c=t.gameObject.AddComponent<SphereCollider>();c.radius=BallRadius;c.enabled=false;
            ballContact=new PhysicsMaterial("Basketball rubber"){bounciness=.67f,dynamicFriction=.52f,staticFriction=.58f,bounceCombine=PhysicsMaterialCombine.Maximum};
            c.sharedMaterial=ballContact;
            var model=Art("Orange basketball",t,ballMesh,ballMaterial).transform;
            var mb=ballMesh.bounds;
            float d=Mathf.Max(mb.size.x,Mathf.Max(mb.size.y,mb.size.z));
            model.localScale=Vector3.one*(2*BallRadius/Mathf.Max(d,.0001f));
            model.localPosition=-model.TransformVector(mb.center);
            StageBall();
        }
        void StageBall()
        {
            flying=false;scored=false;
            if(!ball.isKinematic){ball.linearVelocity=Vector3.zero;ball.angularVelocity=Vector3.zero;}
            ball.collisionDetectionMode=CollisionDetectionMode.Discrete;ball.isKinematic=true;
            ball.GetComponent<SphereCollider>().enabled=false;
            ball.transform.SetParent(eye.transform,false);
            ball.transform.localPosition=new Vector3(.045f,-.17f,.68f);
            ball.transform.localRotation=Quaternion.Euler(-14,28,12);
        }

        public void Throw(Vector2 swipe,float seconds)
        {
            if(flying)return;
            var t=ball.transform;var origin=t.position;t.SetParent(null,true);
            var toRim=rim.position-origin;
            var flat=Vector3.ProjectOnPlane(toRim,Vector3.up);var distance=flat.magnitude;
            var look=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
            if(look.sqrMagnitude<.1f)look=flat.normalized;
            var forward=Vector3.Slerp(look,flat.normalized,.43f).normalized;
            var right=Vector3.Cross(Vector3.up,forward);
            float swipeH=swipe.y/Mathf.Max(1f,Screen.height);
            float offset=swipe.x/Mathf.Max(1f,swipe.y);
            float pace=swipeH/Mathf.Clamp(seconds,.1f,.8f);
            float power=Mathf.Clamp(1f+.24f*(swipeH-.24f)+.065f*(pace-1.05f),.8f,1.18f);
            float flightTime=Mathf.Clamp(.71f+distance*.115f,.76f,1.45f);
            Vector3 vel=(forward*(distance/flightTime)*power) + right*(Mathf.Clamp(offset,-.85f,.85f)*distance/flightTime*.68f);
            vel.y=toRim.y/flightTime-.5f*Physics.gravity.y*flightTime+Mathf.Clamp((power-1f)*1.25f,-.32f,.32f);
            ball.isKinematic=false;ball.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            ball.GetComponent<SphereCollider>().enabled=true;
            ball.linearVelocity=vel;ball.angularVelocity=right*-7f;
            flying=true;HasThrown=true;scored=false;lastLaunch=Time.time;
            lastLocal=rim.InverseTransformPoint(origin);
        }
        // Segment-plane intersection avoids missed high-speed scores; ignore passes from below,
        // outside the actual opening and all repeats by the same ball.
        public static bool MadeBasket(Vector3 from,Vector3 to,float openingRadius,float ballRadius)
        {
            if(from.y<=0 || to.y>0 || to.y>=from.y)return false;
            float t=from.y/(from.y-to.y);
            float x=Mathf.Lerp(from.x,to.x,t),z=Mathf.Lerp(from.z,to.z,t);
            float clearance=Mathf.Max(0,openingRadius-ballRadius);
            return x*x+z*z<=clearance*clearance;
        }
        void FixedUpdate()
        {
            if(!flying || !ball || !rim)return;
            Vector3 local=rim.InverseTransformPoint(ball.position);
            if(!scored && MadeBasket(lastLocal,local,TargetRimDiameter*.5f,BallRadius))
            {
                scored=true;Score++;scoredAt=Time.time;
                foreach(var fx in bursts){fx.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);fx.Play();fx.Emit(26);}
            }
            lastLocal=local;
            if((scored && Time.time-scoredAt>.85f)||Time.time-lastLaunch>3.5f||ball.position.y<transform.position.y-1.2f)StageBall();
        }
        public static GameObject Reticle(Material template)
        {
            var t=new GameObject("Floor placement ring");var line=t.AddComponent<LineRenderer>();
            line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.startWidth=line.endWidth=.012f;
            line.sharedMaterial=MakeMaterial(template,new Color(.26f,1,.75f));line.shadowCastingMode=ShadowCastingMode.Off;
            for(int i=0;i<48;i++){float a=i*2*Mathf.PI/48;line.SetPosition(i,new Vector3(Mathf.Cos(a)*.23f,0,Mathf.Sin(a)*.23f));}
            return t;
        }
        void OnDestroy()
        {
            if(ball)Destroy(ball.gameObject);
            if(ballContact)Destroy(ballContact);
            foreach(var m in owned)if(m)Destroy(m);
        }
    }
}