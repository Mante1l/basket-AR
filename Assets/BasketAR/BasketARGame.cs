using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;

namespace Basket.FloorAR
{
    // One instance, exclusively in BasketAR. No global scene-load or old sample hooks.
    public sealed class BasketARGame : MonoBehaviour
    {
        public Mesh hoopMesh, netMesh, ballMesh;
        public Material ballMaterial;
        public Texture2D hoopAlbedo;
        Camera eye;
        FloorPlacement placement;
        BasketCourt court;
        GameObject marker;
        ARAnchor anchor;
        bool pending, preview, pressing;
        Vector2 start;
        float startTime, retryTime;
        int tapGate;
        string notice;
        static readonly List<ARRaycastHit> Hits = new List<ARRaycastHit>();

        void Start()
        {
            preview = Application.isEditor || !Application.isMobilePlatform;
            var originGo = new GameObject("Court tracking origin");
            originGo.SetActive(false);
            originGo.transform.SetParent(transform, false);
            var offset = new GameObject("Camera offset");
            offset.transform.SetParent(originGo.transform, false);
            var cameraGo = new GameObject("Basket camera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.SetParent(offset.transform,false);
            eye = cameraGo.AddComponent<Camera>();
            eye.nearClipPlane = .03f; eye.farClipPlane = 60f; eye.fieldOfView = 57;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color(.075f,.125f,.17f);
            cameraGo.AddComponent<AudioListener>();
            if (!preview)
            {
                var origin = originGo.AddComponent<XROrigin>();
                origin.CameraFloorOffsetObject = offset;
                origin.Camera = eye;
                origin.CameraYOffset = 0;
                var pose = cameraGo.AddComponent<TrackedPoseDriver>();
                pose.positionInput = new InputActionProperty(new InputAction("Device position",
                    InputActionType.Value, "<HandheldARInputDevice>/devicePosition", expectedControlType:"Vector3"));
                pose.rotationInput = new InputActionProperty(new InputAction("Device rotation",
                    InputActionType.Value, "<HandheldARInputDevice>/deviceRotation", expectedControlType:"Quaternion"));
                pose.ignoreTrackingState = true;
                var cameraManager = cameraGo.AddComponent<ARCameraManager>();
                cameraManager.requestedFacingDirection = CameraFacingDirection.World;
                cameraGo.AddComponent<ARCameraBackground>();
                var plane = originGo.AddComponent<ARPlaneManager>();
                plane.requestedDetectionMode = PlaneDetectionMode.Horizontal;
                placement = new FloorPlacement(plane,originGo.AddComponent<ARRaycastManager>(),originGo.AddComponent<ARAnchorManager>());
                var session = new GameObject("AR session",typeof(ARSession),typeof(ARInputManager));
                session.transform.SetParent(transform,false);
            }
            else
            {
                cameraGo.transform.localPosition = new Vector3(0,1.42f,-2.8f);
                cameraGo.transform.LookAt(new Vector3(0,1f,0));
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Preview surface (not used on device)";
                floor.transform.SetParent(transform,false);
                floor.transform.localPosition = Vector3.down * .07f;
                floor.transform.localScale = new Vector3(14,.1f,14);
                floor.GetComponent<Renderer>().sharedMaterial = BasketCourt.MakeMaterial(ballMaterial,new Color(.12f,.18f,.21f));
            }
            originGo.SetActive(true);
            var lamp = new GameObject("Court key light",typeof(Light));
            lamp.transform.SetParent(transform,false); lamp.transform.rotation=Quaternion.Euler(43,-38,0);
            var light = lamp.GetComponent<Light>(); light.type=LightType.Directional; light.intensity=1.15f;
            marker=BasketCourt.Reticle(ballMaterial);
            marker.transform.SetParent(transform,false); marker.SetActive(false);
            Application.targetFrameRate = 60;
        }

        sealed class FloorPlacement
        {
            internal readonly ARPlaneManager planes; internal readonly ARRaycastManager ray; internal readonly ARAnchorManager anchors;
            internal FloorPlacement(ARPlaneManager p, ARRaycastManager r, ARAnchorManager a){planes=p;ray=r;anchors=a;}
        }

        bool FloorAt(Vector2 screen, out Pose pose)
        {
            pose=default;
            if (preview)
            {
                // In desktop preview use a fixed floor mark so play is possible even with no XR hardware.
                pose = new Pose(Vector3.zero,Quaternion.identity); return true;
            }
            if (ARSession.state != ARSessionState.SessionTracking || placement == null ||
                !placement.ray.Raycast(screen,Hits,TrackableType.PlaneWithinPolygon)) return false;
            foreach(var hit in Hits)
            {
                var plane = placement.planes.GetPlane(hit.trackableId);
                if (!plane || plane.alignment != PlaneAlignment.HorizontalUp ||
                    plane.trackingState != TrackingState.Tracking || plane.subsumedBy) continue;
                // Don't accept ceilings, tiny/unusable hits at the camera, or distant scenery.
                var classes=plane.classifications;
                bool knownFloor=(classes & PlaneClassifications.Floor)!=0;
                if(classes!=PlaneClassifications.None && !knownFloor) continue;
                // ARCore can report no semantic label. A downward tap and sufficient
                // vertical separation are our fallback, not a claim that every flat surface is floor.
                Vector3 p=hit.pose.position;
                if(!knownFloor && eye.transform.position.y-p.y < .8f) continue;
                if (eye.transform.position.y-p.y < .28f || hit.distance < .45f || hit.distance > 6f) continue;
                Vector3 away=Vector3.ProjectOnPlane(p-eye.transform.position,Vector3.up);
                if (away.sqrMagnitude < .04f) continue;
                pose=new Pose(p,Quaternion.LookRotation(away.normalized)); return true;
            }
            return false;
        }

        async void Place(Pose pose)
        {
            if(pending || court!=null) return;
            pending=true;
            Transform attachment=null;
            try
            {
                if(!preview)
                {
                    var r=await placement.anchors.TryAddAnchorAsync(pose);
                    if(!this) { if(r.value) Destroy(r.value.gameObject); return; }
                    if(!r.status.IsSuccess() || !r.value) {notice="Не удалось закрепить. Наведи на пол ещё раз."; retryTime=Time.time+2; return;}
                    anchor=r.value; attachment=anchor.transform;
                }
                var board=BasketCourt.Create(this,eye);
                board.transform.SetPositionAndRotation(pose.position,pose.rotation);
                board.transform.SetParent(attachment?attachment:transform,true);
                court=board; marker.SetActive(false); tapGate=Time.frameCount+1; pressing=false;
            }
            catch(Exception e){Debug.LogException(e,this);notice="Не удалось поставить корзину.";retryTime=Time.time+3;}
            finally {pending=false;}
        }

        void ReadPointer(out bool down,out bool up,out Vector2 p)
        {
            if(Touchscreen.current!=null && (Touchscreen.current.primaryTouch.press.isPressed ||
                Touchscreen.current.primaryTouch.press.wasReleasedThisFrame))
            {
                var t=Touchscreen.current.primaryTouch; down=t.press.wasPressedThisFrame;
                up=t.press.wasReleasedThisFrame && t.phase.ReadValue()!=UnityEngine.InputSystem.TouchPhase.Canceled;
                if(t.phase.ReadValue()==UnityEngine.InputSystem.TouchPhase.Canceled) pressing=false;
                p=t.position.ReadValue();return;
            }
            var m=Mouse.current; down=m!=null&&m.leftButton.wasPressedThisFrame;
            up=m!=null&&m.leftButton.wasReleasedThisFrame;p=m!=null?m.position.ReadValue():default;
        }

        void Update()
        {
            if(!eye) return;
            ReadPointer(out bool down,out bool up,out Vector2 p);
            if(!court)
            {
                bool ok=FloorAt(new Vector2(Screen.width*.5f,Screen.height*.43f), out Pose center);
                marker.SetActive(ok&&!pending); if(ok) marker.transform.SetPositionAndRotation(center.position+Vector3.up*.015f,center.rotation);
                if(down&&!pending)
                {
                    if(FloorAt(p,out Pose tapped)) Place(tapped);
                    // A tap on an invalid surface must not place on a different surface.
                }
                return;
            }
            if(!preview && (ARSession.state!=ARSessionState.SessionTracking || !anchor || anchor.trackingState!=TrackingState.Tracking))
            {pressing=false;return;}
            if(Time.frameCount<=tapGate || !court.CanThrow) {pressing=false;return;}
            if(down) {start=p;startTime=Time.unscaledTime;pressing=true;}
            if(up && pressing)
            {
                pressing=false;
                Vector2 delta=p-start;
                if(delta.y < Screen.height*.044f) return;
                court.Throw(delta, Mathf.Max(.065f,Time.unscaledTime-startTime));
            }
        }

        void OnApplicationFocus(bool focus){if(!focus) pressing=false;}
        void OnGUI()
        {
            if(!eye)return;
            var safe=Screen.safeArea;
            float scale=Mathf.Clamp(Mathf.Min(safe.width/410f,safe.height/600f),.65f,3.8f);
            var old=GUI.matrix; var oldColor=GUI.color;
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,Vector3.one*scale);
            float w=safe.width/scale,h=safe.height/scale;
            GUIStyle txt=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=18,fontStyle=FontStyle.Bold,wordWrap=true};
            txt.normal.textColor=Color.white;
            string message;
            if(!court)
            {
                message=preview?"Нажми, чтобы поставить корзину":ARSession.state==ARSessionState.Unsupported?"На этом устройстве AR недоступна":
                    pending?"Закрепляем корзину…":Time.time<retryTime?notice:
                    marker.activeSelf?"Коснись пола, чтобы поставить корзину":"Медленно наведи камеру на освещённый пол";
                if(!preview && !Application.HasUserAuthorization(UserAuthorization.WebCam) && Application.platform==RuntimePlatform.IPhonePlayer)
                    message="Разреши доступ к камере в настройках приложения";
            }
            else message=(!preview && (ARSession.state!=ARSessionState.SessionTracking||!anchor||anchor.trackingState!=TrackingState.Tracking))?"Удерживай телефон спокойно для восстановления трекинга":
                court.ScoreFlash?"Попадание!":court.CanThrow?(court.HasThrown?"Свайп вверх для броска":"Проведи пальцем вверх к кольцу"): " ";
            GUI.color=new Color(.025f,.09f,.12f,.86f); GUI.DrawTexture(new Rect(12,12,100,37),Texture2D.whiteTexture);
            GUI.color=Color.white;GUI.Label(new Rect(12,12,100,37),"СЧЁТ  "+(court?court.Score:0),txt);
            if(!string.IsNullOrWhiteSpace(message))
            {
                GUI.color=new Color(.025f,.09f,.12f,.84f);GUI.DrawTexture(new Rect(12,h-72,w-24,54),Texture2D.whiteTexture);
                GUI.color=Color.white;GUI.Label(new Rect(20,h-72,w-40,54),message,txt);
            }
            if(court && !court.HasThrown && court.CanThrow)
            {
                Vector3 target=eye.WorldToScreenPoint(court.RimWorld);
                if(target.z>0)
                {
                    var a=new Vector2(w*.5f,h*.77f);
                    var b=new Vector2(Mathf.Clamp((target.x-safe.x)/scale,26,w-26),Mathf.Clamp((safe.yMax-target.y)/scale,60,h*.65f));
                    var direction=(b-a).normalized; b=a+direction*Mathf.Clamp(Vector2.Distance(a,b)*.54f,33,96);
                    var normal=new Vector2(-direction.y,direction.x);
                    GUI.color=new Color(.38f,1f,.79f,.84f); DrawLine(a,b,3);DrawLine(b,b-direction*14+normal*8,3);DrawLine(b,b-direction*14-normal*8,3);
                }
            }
            GUI.matrix=old;GUI.color=oldColor;
        }
        static void DrawLine(Vector2 a,Vector2 b,float width)
        {
            var m=GUI.matrix;GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg,a);
            GUI.DrawTexture(new Rect(a.x,a.y-width*.5f,Vector2.Distance(a,b),width),Texture2D.whiteTexture);GUI.matrix=m;
        }
    }
}