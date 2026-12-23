using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Batch-only preview. Does not load a player, edit a prefab or save a scene.
public static class CloudPanelVerification
{
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use batch mode for cloud UI captures.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        string folder=Path.Combine(Path.GetTempPath(),"catquest-cloud-panels");
        Directory.CreateDirectory(folder);
        var camera=new GameObject("Preview camera",typeof(Camera)).GetComponent<Camera>();
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color32(88,162,206,255);
        camera.orthographic=true;
        camera.transform.position=new Vector3(0,0,-100);
        var canvas=new GameObject("Preview canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=camera;
        GameObject Copy(string path) => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path),canvas.transform,false);
        var reference=Copy("Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/Prefabs/Prefabs_DemoScene_Panels/Light/Settings.prefab");
        var root=Copy("Assets/Prefabs/Settings/Settings.prefab");
        var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Canvas.prefab");
        var boss=source.GetComponentInChildren<BossPageUI>(true);
        var guide=Object.Instantiate(source.GetComponentInChildren<TutorialController>(true),canvas.transform,false);
        var guideReference=Copy("Assets/Packages/UI/Layer Lab/GUI Pro-SimpleCasual/Prefabs/Prefabs_DemoScene_Panels/Light/Lobby_Tutorial_Message.prefab");
        guideReference.SetActive(false);
        guide.gameObject.SetActive(false);
        // ChallengePreview derives its size from the arena via stretch anchors.
        // Preserve the authored button + both inset parent rectangles.
        RectTransform Frame(RectTransform original,Transform parent) {
            var result=new GameObject(original.name,typeof(RectTransform)).GetComponent<RectTransform>();
            result.SetParent(parent,false);
            result.anchorMin=original.anchorMin; result.anchorMax=original.anchorMax;
            result.offsetMin=original.offsetMin; result.offsetMax=original.offsetMax;
            return result;
        }
        var arena=(RectTransform)boss.action.transform.parent;
        var frame=Frame(arena,Frame((RectTransform)arena.parent,canvas.transform));
        var action=Object.Instantiate(boss.action,frame,false);
        var caption=action.GetComponentInChildren<TMP_Text>(true);
        caption.text="Resume";
        var panel=root.GetComponent<SettingsPanelUI>();
        // Edit-mode renders do not run AppUpdatePanel.OnEnable.
        root.GetComponent<AppUpdatePanel>().entryLabel.text = "Updates  ·  v" + PlayerSettings.bundleVersion;
        foreach (Transform child in root.transform) child.gameObject.SetActive(false);
        var view=new CloudPanelView(panel,null,null);
        panel.accountIdentity.text="Play locally. Connect when you are ready.";
        panel.googleSignIn.gameObject.SetActive(true);
        panel.accountStatus.text="Sign in to connect your Google account.";
        panel.signOut.gameObject.SetActive(false);
        panel.retryUpload.gameObject.SetActive(false);
        panel.replaceStatistics.gameObject.SetActive(false);
        panel.comparison.gameObject.SetActive(false);
        foreach (var size in new[] {new Vector2Int(1920,1080),new Vector2Int(1280,720),new Vector2Int(960,540),new Vector2Int(844,390),new Vector2Int(390,844)})
        {
            // Match Canvas.prefab's 1920 x 1080 reference, width/height weight 0.5.
            float factor=Mathf.Sqrt(size.x*size.y/(1920f*1080f));
            ((RectTransform)canvas.transform).sizeDelta=new Vector2(size.x/factor,size.y/factor);
            camera.orthographicSize=size.y/(2*factor);
            camera.aspect=(float)size.x/size.y;
            var texture=RenderTexture.GetTemporary(size.x,size.y,24);
            camera.targetTexture=texture;
            void Save(string name)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                var active=RenderTexture.active;
                RenderTexture.active=texture;
                var png=new Texture2D(size.x,size.y,TextureFormat.RGB24,false);
                png.ReadPixels(new Rect(0,0,size.x,size.y),0,0);
                png.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+"-"+size.x+".png"),png.EncodeToPNG());
                Object.DestroyImmediate(png);
                RenderTexture.active=active;
            }
            root.SetActive(false);
            action.gameObject.SetActive(false);
            reference.SetActive(true);
            var sample=(RectTransform)reference.transform.Find("Popup");
            if(sample) {
                var viewport=((RectTransform)canvas.transform).rect;
                sample.localScale=Vector3.one*Mathf.Min(1,viewport.width/(sample.rect.width+120f),viewport.height/(sample.rect.height+260f));
            }
            Save("simplecasual");
            reference.SetActive(false);
            if (size.x >= 960) {
                guideReference.SetActive(true);
                Save("simplecasual-guide");
                guideReference.SetActive(false);
                guide.gameObject.SetActive(true);
                guide.panel.SetActive(true);
                guide.nextLabel.text="Continue";
                void Guide(string name, string message) {
                    guide.dialogue.Show("Master Loke",message);
                    guide.dialogue.Complete();
                    Canvas.ForceUpdateCanvases();
                    guide.SendMessage("Position",false);
                    Save(name);
                    if(guide.dialogue.body.isTextOverflowing) throw new InvalidOperationException("Guide text overflows at "+size);
                }
                Guide("pet-guide",TutorialController.WindowsPetGuide);
                Guide("pet-settings-guide",TutorialController.WindowsPetSettingsGuide);
                guide.gameObject.SetActive(false);
            }
            action.gameObject.SetActive(true);
            Save("resume");
            if(caption.isTextOverflowing) throw new InvalidOperationException("Resume caption overflows.");
            action.gameObject.SetActive(false);
            root.SetActive(true);
            view.Page.SetActive(false);
            if (size.x >= 960) {
                panel.settingsPage.SetActive(true);
                panel.DisplayPetMode(true);
                Save("desktop-pet");
                panel.DisplayPetMode(false);
                Save("training-window");
                var row = panel.settingsPage.transform.Find("Popup/PetWidgetMode");
                if (!row) throw new InvalidOperationException("Missing pet controls");
                foreach (var text in row.GetComponentsInChildren<TMP_Text>())
                    if (text.isTextOverflowing) throw new InvalidOperationException("Pet mode label clipped: " + text.text);
                panel.settingsPage.SetActive(false);
            }
            panel.accountPage.SetActive(true);
            view.Fit();
            Save("account");
            panel.accountPage.SetActive(false);
            view.Page.SetActive(true);
            view.Fit();
            // The runtime SettingsToggleVisual.Update loop does not run in edit mode.
            void PreviewSwitch(string label,bool on)
            {
                view.SetSwitch(label,on,null);
                var toggle=view.Switch.GetComponent<SettingsToggleVisual>();
                if(!toggle) throw new InvalidOperationException("Missing settings toggle art.");
                toggle.handle.anchoredPosition=new Vector2(on?toggle.travel:-toggle.travel,0);
                toggle.track.sprite=on?toggle.onSprite:toggle.offSprite;
                toggle.track.color=on?toggle.onColor:toggle.offColor;
                toggle.handle.GetComponent<Image>().color=on?toggle.handleOnColor:toggle.handleOffColor;
            }
            view.Locked("Player One",null);
            Save("unlock");
            view.Begin("Cloud sync","Sync is on","Player One\nYour private save is shared only with devices you enable.",
                "Daily reset time zone   Asia/Kuala_Lumpur","2 changes need your review.");
            PreviewSwitch("Sync on this device",true);
            view.Buttons("Sync now",null,"Time zone",null,"Review edits",null);
            Save("home");
            view.Begin("Choose a save","Which progress should continue?","Choose one main save for all synced devices.",
                "You can also import unfinished tasks from the other save.","Coins, equipment and rewards will not be added together.");
            view.Left.text="This device\nLevel 5    •    470 Fish Coins\n26 tasks    •    84 in history";
            view.Right.text="Cloud\nLevel 8    •    900 Fish Coins\n33 tasks    •    101 in history";
            view.Buttons("Use cloud",null,"Use this device",null,"Cancel",null);
            Save("compare");
            view.ReplacementWarning(12,"Review notes   •   Plan the weekend");
            PreviewSwitch("Import 2 unfinished tasks",false);
            view.Buttons("Confirm and sync",null,"Cancel",null);
            Save("replacement");
            if(view.Detail.isTextOverflowing || view.Status.isTextOverflowing || view.SwitchLabel.isTextOverflowing)
                throw new InvalidOperationException("Cloud replacement warning overflows at "+size);
            view.Begin("Review changes","One task, two versions","Task title","Original   Complete the report",
                "Other tasks keep syncing while you decide.");
            view.Left.text="Submitted edit\nFinish the report on Friday";
            view.Right.text="Cloud version\nShare the report with Morgan";
            view.Buttons("Keep cloud",null,"Keep edit",null,"Merge edits",null);
            Save("conflict");
            view.Begin("Merge changes","Description","Cloud version\nInclude the revised total.","","Change 2 of 2");
            view.Input("Description","Send the report on Friday. Include the revised total.",500,true);
            view.Buttons("Save changes",null,"Load cloud",null,"Cancel",null);
            Save("merge");
            camera.targetTexture=null;
            RenderTexture.ReleaseTemporary(texture);
        }
        Debug.Log("CLOUD_PANEL_PASS "+folder);
    }
}
