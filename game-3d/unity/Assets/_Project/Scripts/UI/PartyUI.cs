using OffScript.Brains;
using OffScript.Characters;
using OffScript.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// Phase 5 party controls (placeholder look; the real HUD is Phase 7):
    /// · hold Tab: switch wheel (slow motion, move the mouse toward a character or press 1/2/3, release to switch)
    /// · 1 / 2 / 3: switch straight away
    /// · O: orders — pick a teammate, then a place, "follow me" or "wait here"
    /// · radio subtitles at the bottom.
    /// </summary>
    public class PartyUI : MonoBehaviour
    {
        public Party party;

        Font _font;
        RectTransform _canvas;
        GameObject _wheel;
        Image[] _slots;
        Text[] _slotText;
        Text _orderText, _radioText;
        GameObject _orderPanel;
        int _wheelChoice = -1;
        Vector2 _wheelAim;
        enum OrderStep { Closed, Who, Where }
        OrderStep _step;
        int _orderWho;

        static readonly string[] PlaceIds =
            { IslandLayout.Harbour, IslandLayout.Lighthouse, IslandLayout.Bridge, IslandLayout.Forest, IslandLayout.Temple, IslandLayout.Chamber };

        void Start()
        {
            _font = UIKit.BodyFont;
            var cgo = new GameObject("PartyCanvas", typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            _canvas = cgo.GetComponent<RectTransform>();

            // Switch wheel: three cards around the centre (top, bottom-left, bottom-right).
            _wheel = new GameObject("Wheel", typeof(RectTransform));
            _wheel.transform.SetParent(_canvas, false);
            Dim(_wheel.transform);
            _slots = new Image[3];
            _slotText = new Text[3];
            var pos = new[] { new Vector2(0, 190), new Vector2(-230, -140), new Vector2(230, -140) };
            for (int i = 0; i < 3; i++)
            {
                var card = new GameObject("Slot" + i, typeof(RectTransform), typeof(Image));
                card.transform.SetParent(_wheel.transform, false);
                var rt = card.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(300, 150);
                rt.anchoredPosition = pos[i];
                _slots[i] = card.GetComponent<Image>();
                _slots[i].sprite = UIKit.Rounded; _slots[i].type = Image.Type.Sliced;
                _slotText[i] = Label(card.transform, "", 26, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(290, 140));
            }
            Label(_wheel.transform, "Release Tab to switch", 22, TextAnchor.MiddleCenter, new Vector2(0, -330), new Vector2(600, 40));
            _wheel.SetActive(false);

            // Orders.
            _orderPanel = new GameObject("Orders", typeof(RectTransform), typeof(Image));
            _orderPanel.transform.SetParent(_canvas, false);
            var ort = _orderPanel.GetComponent<RectTransform>();
            ort.anchorMin = ort.anchorMax = ort.pivot = new Vector2(1, 0.5f);
            ort.anchoredPosition = new Vector2(-30, 40);
            ort.sizeDelta = new Vector2(430, 420);
            _orderPanel.GetComponent<Image>().color = UIKit.Ink;
            _orderPanel.GetComponent<Image>().sprite = UIKit.Rounded;
            _orderPanel.GetComponent<Image>().type = Image.Type.Sliced;
            _orderText = Label(_orderPanel.transform, "", 24, TextAnchor.UpperLeft, Vector2.zero, new Vector2(390, 390));
            _orderPanel.SetActive(false);

            // Radio subtitles.
            _radioText = Label(_canvas, "", 25, TextAnchor.LowerCenter, new Vector2(0, -200), new Vector2(1500, 160));
            _radioText.supportRichText = true;
        }

        void Dim(Transform parent)
        {
            var bg = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(parent, false);
            var rt = bg.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.sizeDelta = new Vector2(4000, 3000);
            bg.GetComponent<Image>().color = new Color(0, 0, 0, 0.35f);
        }

        Text Label(Transform parent, string text, int size, TextAnchor anchor, Vector2 pos, Vector2 box)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Shadow));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = anchor; t.color = Color.white; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            go.GetComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            return t;
        }

        void Update()
        {
            if (party == null || party.Active == null) return;
            var kb = Keyboard.current;
            bool blocked = GameMenus.MenuOpen || MapUI.FullOpen || StoryHUD.EndingShown || OffScript.Story.GameSession.InMenu || RadioChat.Open;
            if (kb != null && !blocked)
            {
                if (StoryHUD.TwistMenuOpen) { }
                else if (_step != OrderStep.Closed) HandleOrders(kb);
                else
                {
                    HandleWheel(kb);
                    if (!_wheel.activeSelf)
                    {
                        if (kb.digit1Key.wasPressedThisFrame) party.SwitchTo(0);
                        if (kb.digit2Key.wasPressedThisFrame) party.SwitchTo(1);
                        if (kb.digit3Key.wasPressedThisFrame) party.SwitchTo(2);
                        if (kb.oKey.wasPressedThisFrame) { _step = OrderStep.Who; _orderPanel.SetActive(true); }
                    }
                }
            }
            RefreshOrders();
            RefreshRadio();
        }

        // ------------------------------------------------------------------ switch wheel

        void HandleWheel(Keyboard kb)
        {
            if (kb.tabKey.wasPressedThisFrame && !party.Switching)
            {
                _wheel.SetActive(true);
                _wheelChoice = party.ActiveIndex;
                _wheelAim = Vector2.zero;
                Time.timeScale = 0.25f;           // GTA-style slow motion while choosing
                party.player.InputEnabled = false;
            }
            if (!_wheel.activeSelf) return;

            if (Mouse.current != null)
            {
                _wheelAim += Mouse.current.delta.ReadValue();
                _wheelAim = Vector2.ClampMagnitude(_wheelAim, 200);
                if (_wheelAim.magnitude > 60)
                {
                    float ang = Mathf.Atan2(_wheelAim.y, _wheelAim.x) * Mathf.Rad2Deg;   // 90 top, ~-140 bottom-left, ~-40 bottom-right
                    _wheelChoice = ang > 30 && ang < 150 ? 0 : (ang >= 150 || ang < -90) ? 1 : 2;
                }
            }
            if (kb.digit1Key.wasPressedThisFrame) _wheelChoice = 0;
            if (kb.digit2Key.wasPressedThisFrame) _wheelChoice = 1;
            if (kb.digit3Key.wasPressedThisFrame) _wheelChoice = 2;

            for (int i = 0; i < 3; i++)
            {
                var p = party.members[i].Current;
                bool sel = i == _wheelChoice;
                _slots[i].color = sel ? new Color(p.Color.r, p.Color.g, p.Color.b, 0.95f) : new Color(0.08f, 0.1f, 0.13f, 0.85f);
                string status = i == party.ActiveIndex && !party.WatchMode ? "you" : StatusOf(i);
                _slotText[i].text = $"<b>{p.Name}</b>\n<size=20>{p.Title}</size>\n<size=18>{status}</size>";
                _slotText[i].color = sel ? new Color(0.05f, 0.05f, 0.05f) : p.Color;
            }

            if (kb.tabKey.wasReleasedThisFrame)
            {
                _wheel.SetActive(false);
                Time.timeScale = OffScript.Story.GameSession.NormalTimeScale;
                party.player.InputEnabled = true;
                if (_wheelChoice >= 0 && _wheelChoice != party.ActiveIndex) party.SwitchTo(_wheelChoice);
            }
        }

        // ------------------------------------------------------------------ orders

        void HandleOrders(Keyboard kb)
        {
            if (kb.escapeKey.wasPressedThisFrame) { GameMenus.ConsumeEscape(); Close(); return; }
            if (kb.oKey.wasPressedThisFrame) { Close(); return; }
            int d = Digit(kb);
            if (d < 0) return;
            if (_step == OrderStep.Who)
            {
                if (d >= 1 && d <= 3 && d - 1 != party.ActiveIndex) { _orderWho = d - 1; _step = OrderStep.Where; }
                return;
            }
            if (d >= 1 && d <= 6) party.OrderGoTo(_orderWho, PlaceIds[d - 1]);
            else if (d == 7) party.OrderFollow(_orderWho);
            else if (d == 8) party.OrderWait(_orderWho);
            else if (d == 9) party.OrderCarryOn(_orderWho);
            else return;
            Close();
        }

        void Close() { _step = OrderStep.Closed; _orderPanel.SetActive(false); }

        static int Digit(Keyboard kb)
        {
            var keys = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) return i + 1;
            return -1;
        }

        void RefreshOrders()
        {
            if (_step == OrderStep.Closed) return;
            var sb = new System.Text.StringBuilder("<b>RADIO ORDERS</b>   <size=18>(O / Esc closes)</size>\n\n");
            if (_step == OrderStep.Who)
            {
                sb.Append("Who?\n");
                for (int i = 0; i < 3; i++)
                {
                    if (i == party.ActiveIndex) continue;
                    var p = party.members[i].Current;
                    sb.Append($"  <b>{i + 1}</b>  <color=#{ColorUtility.ToHtmlStringRGB(p.Color)}>{p.Name}</color>  <size=18>{StatusOf(i)}</size>\n");
                }
            }
            else
            {
                var p = party.members[_orderWho].Current;
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(p.Color)}>{p.Name}</color>, go to:\n");
                for (int i = 0; i < PlaceIds.Length; i++) sb.Append($"  <b>{i + 1}</b>  {IslandLayout.GetPlace(PlaceIds[i]).Name}\n");
                sb.Append("  <b>7</b>  Follow me\n  <b>8</b>  Wait there\n");
                if (party.StoryMode) sb.Append("  <b>9</b>  Carry on with your own plan\n");
            }
            _orderText.text = sb.ToString();
        }

        string StatusOf(int i)
        {
            var pl = party.Planner(i);
            if (pl != null && party.StoryMode && !pl.Suspended) return "plan: " + pl.Strategy.Replace('_', ' ');
            return party.Ai(i).Status;
        }

        void RefreshRadio()
        {
            var sb = new System.Text.StringBuilder();
            int shown = 0;
            if (GameMenus.MenuOpen || MapUI.FullOpen || StoryHUD.EndingShown || OffScript.Story.GameSession.InMenu || Cutscenes.Playing) { _radioText.text = ""; return; }
            for (int i = party.Radio.Count - 1; i >= 0 && shown < 2; i--)
            {
                var l = party.Radio[i];
                float age = Time.unscaledTime - l.Time;
                if (age > 7f) break;
                sb.Insert(0, l.Who.Length > 0
                    ? $"<color=#{ColorUtility.ToHtmlStringRGB(l.Color)}><b>{l.Who}:</b></color> {l.Text}\n"
                    : $"<color=#{ColorUtility.ToHtmlStringRGB(l.Color)}>{l.Text}</color>\n");
                shown++;
            }
            _radioText.text = sb.ToString();
        }
    }
}
