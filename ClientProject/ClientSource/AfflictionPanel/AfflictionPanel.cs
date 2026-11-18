// Copyright (c) 2026 Retype15
// This file is licensed under the GNU GPLv3.
// See the LICENSE file in the project root for details.

#pragma warning disable IDE0130
#pragma warning disable IDE0290

using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using SOS;

namespace DummySimulator
{
    // MARK: - Clinic SIM
    [AutoRegister("SOS.Tab.Simulator", 10)]
    public class DummySimulator : ISOSTab, IDisposable
    {
        private const int MENU_WIDTH = 280;
        private const int MENU_HEIGHT = 220;

        private const float HEADER_HEIGHT = 0.10f;
        private const float HEALTH_BAR_HEIGHT = 0.05f;
        private const float SPACING_HEIGHT = 0.02f;
        private const float BODY_HEIGHT = 0.70f;
        private const float TREATMENT_HEIGHT = 0.13f;
        private const float HEADER_ICON_WIDTH = 0.22f;

        private static GUIComponent? activeAfflictionMenu;
        private static Prefab? CurrentPrefab;
        private GUIListBox? _affList;
        private GUIFrame? _rootContainer;
        private GUICustomComponent? _headerIcon;
        private CharacterHealth? _headerIconHealth;
        private Action<SpriteBatch, GUICustomComponent>? _headerIconDraw;

        public bool CanHandle(Prefab prefab) => prefab is ItemPrefab || prefab is AfflictionPrefab;

        public void Init(GUIFrame container, GUIButton tabButton)
        {
            _rootContainer = container;

            var simView = new GUIFrame(new RectTransform(new Vector2(1f, 0.88f), container.RectTransform, Anchor.TopCenter), style: null)
            {
                CanBeFocused = false
            };

            SimulatorColumn.Attach(simView, container);

            _ = new GUICustomComponent(new RectTransform(Vector2.Zero, simView.RectTransform),
                onUpdate: (dt, c) =>
                {
                    ClinicalSimulatorManager.Update(dt);
                    SimulatorColumn.Update();

                    if (activeAfflictionMenu != null)
                    {
                        if (PlayerInput.PrimaryMouseButtonClicked() && !activeAfflictionMenu.Rect.Contains(PlayerInput.MousePosition.ToPoint()))
                        {
                            activeAfflictionMenu.Parent?.RemoveChild(activeAfflictionMenu);
                            activeAfflictionMenu = null;
                        }
                    }

                    var health = ClinicalSimulatorManager.Patient?.CharacterHealth;
                    if (health == null) return;

                    if (health.healthWindow is GUIFrame nativeWindow)
                    {
                        if (nativeWindow.RectTransform.Parent != simView.RectTransform)
                            AttachNativeWindow(health, nativeWindow, simView);

                        ReserveToolColumn(nativeWindow, simView);
                        NormalizeOverflowingHeader(health);
                    }

                    bool primaryClicked = PlayerInput.PrimaryMouseButtonClicked();
                    bool secondaryClicked = PlayerInput.SecondaryMouseButtonClicked();

                    if ((primaryClicked || secondaryClicked) && simView.Rect.Contains(PlayerInput.MousePosition.ToPoint()))
                    {
                        // iconos de afliccion
                        if (Barotrauma.GUI.MouseOn?.UserData is Affliction highlightedAff)
                        {
                            if (primaryClicked) API.Emit<Prefab>(CommKeys.SelectTarget, highlightedAff.Prefab);
                            else if (secondaryClicked) ShowSimulationMenu(container, highlightedAff.Prefab, null);
                            return;
                        }

                        // Lista de aflicciones
                        if (_affList != null && _affList.Rect.Contains(PlayerInput.MousePosition.ToPoint()))
                        {
                            var hovered = _affList.Content.Children.FirstOrDefault(child => child.Rect.Contains(PlayerInput.MousePosition.ToPoint()));
                            if (hovered?.UserData is Affliction affFromList)
                            {
                                if (primaryClicked) API.Emit<Prefab>(CommKeys.SelectTarget, affFromList.Prefab);
                                else if (secondaryClicked) ShowSimulationMenu(container, affFromList.Prefab, null);
                                return;
                            }
                        }

                        // Partes del cuerpo
                        if (secondaryClicked && ClinicalSimulatorManager.HighlightedLimbField?.GetValue(health) is int highlighted && highlighted >= 0)
                        {
                            var limbHealth = health.limbHealths[highlighted];
                            var limb = health.Character.AnimController.Limbs.FirstOrDefault(l => health.GetMatchingLimbHealth(l) == limbHealth);
                            if (limb != null && CurrentPrefab != null)
                                ShowSimulationMenu(container, CurrentPrefab, limb);
                        }
                    }
                });

            var toolbar = new GUIFrame(new RectTransform(new Vector2(1f, 0f), container.RectTransform, Anchor.BottomCenter), style: "GUIFrameBottom")
            {
                RectTransform = { MinSize = new Point(0, 38), MaxSize = new Point(int.MaxValue, 38) }
            };
            var tools = new GUILayoutGroup(new RectTransform(new Vector2(0.95f, 0f), toolbar.RectTransform, Anchor.Center) { MinSize = new Point(0, 26), MaxSize = new Point(int.MaxValue, 26) }, isHorizontal: true) { Stretch = true, AbsoluteSpacing = 15 };

            var hpText = new GUITextBlock(new RectTransform(new Vector2(0.12f, 1f), tools.RectTransform), "HP: 100%", font: GUIStyle.SubHeadingFont, textAlignment: Alignment.Center);
            _ = new GUICustomComponent(new RectTransform(Vector2.Zero, tools.RectTransform), onUpdate: (dt, c) =>
            {
                if (ClinicalSimulatorManager.Patient != null)
                {
                    int v = (int)ClinicalSimulatorManager.Patient.CharacterHealth.Vitality;
                    hpText.Text = (v > -100) ? $"HP: {v}%" : TextManager.Get("deceased").ToUpper();
                    hpText.TextColor = v <= 0 ? Color.Red : (v < 50 ? Color.Orange : Color.Lime);
                }
            });

            var medicalLayout = new GUILayoutGroup(new RectTransform(new Vector2(0.22f, 1f), tools.RectTransform), isHorizontal: true) { Stretch = true, AbsoluteSpacing = 4 };
            _ = new GUITextBlock(new RectTransform(new Vector2(0.4f, 1f), medicalLayout.RectTransform), Texts.Get("sos.sim.medical_skill", "MED"), font: GUIStyle.SmallFont, textAlignment: Alignment.CenterRight)
            {
                ToolTip = Texts.Get("sos.sim.medical_skill_tooltip", "Medical skill the dummy operates with.")
            };

            var medicalInput = new GUINumberInput(new RectTransform(new Vector2(0.6f, 1f), medicalLayout.RectTransform), NumberType.Int)
            {
                MinValueInt = 0,
                MaxValueInt = 100,
                IntValue = ClinicalSimulatorManager.MedicalSkill,
                ToolTip = Texts.Get("sos.sim.medical_skill_tooltip", "Medical skill the dummy operates with."),
                OnValueChanged = input => ClinicalSimulatorManager.SetMedicalSkill(input.IntValue)
            };

            var playBtn = new GUIButton(new RectTransform(new Vector2(0.19f, 1f), tools.RectTransform), "START", style: "DeviceButton")
            {
                OnDrawToolTip = component => component.ToolTip = ClinicalSimulatorManager.IsPlaying ?
                    Texts.Get("sos.sim.pause_tooltip", "Pauses the clinical simulation.") :
                    Texts.Get("sos.sim.play_tooltip", "Starts the clinical simulation."),
                OnClicked = (_, _) => { ClinicalSimulatorManager.HasPlaying(!ClinicalSimulatorManager.IsPlaying); return true; }
            };
            _ = new GUICustomComponent(new RectTransform(Vector2.Zero, playBtn.RectTransform), onUpdate: (dt, c) =>
            {
                playBtn.Text = ClinicalSimulatorManager.IsPlaying ? "PAUSE" : "START";
            });

            var speedDropdown = new GUIDropDown(new RectTransform(new Vector2(0.19f, 1f), tools.RectTransform), text: "Speed", elementCount: 4, dropAbove: true)
            {
                ToolTip = Texts.Get("sos.sim.speedDropdown", "More than x1 are still in progress. \nIt's work fine in Singleplayer, but not at all in Multiplayer."),
                OnSelected = (comp, obj) =>
                {
                    string s = (string)obj;
                    ClinicalSimulatorManager.SetTimeScale(s switch { "x1" => 1f, "x2" => 2f, "x5" => 5f, "x10" => 10f, _ => 1f });
                    return true;
                },
            };
            foreach (string s in new[] { "x1", "x2", "x5", "x10" }) speedDropdown.AddItem(s, s);
            speedDropdown.SelectItem("x1");

            var actionBtn = new GUIButton(new RectTransform(new Vector2(0.19f, 1f), tools.RectTransform), "DROP", style: "DeviceButton")
            {
                OnDrawToolTip = component => component.ToolTip = ClinicalSimulatorManager.HasStarted ?
                    Texts.Get("sos.sim.reset_tooltip", "Resets the patient's health to its initial state.") :
                    Texts.Get("sos.sim.drop_tooltip", "Discards the current patient."),
                OnClicked = (_, _) =>
                {
                    if (ClinicalSimulatorManager.HasStarted)
                    {
                        ClinicalSimulatorManager.DiscardPatient();
                    }
                    else
                    {
                        if (ClinicalSimulatorManager.Patient != null && ClinicalSimulatorManager.Patient.IsDead)
                            ClinicalSimulatorManager.DiscardPatient();
                        else
                            ClinicalSimulatorManager.ResetPatient();
                    }
                    return true;
                }
            };
            _ = new GUICustomComponent(new RectTransform(Vector2.Zero, actionBtn.RectTransform), onUpdate: (dt, c) =>
            {
                actionBtn.Text = ClinicalSimulatorManager.HasStarted ? "DROP" : "RESET";
            });
        }

        private void AttachNativeWindow(CharacterHealth health, GUIFrame nativeWindow, GUIFrame simView)
        {
            ClinicalSimulatorManager.RegisterHijackedWindow(nativeWindow);

            nativeWindow.RectTransform.Parent = simView.RectTransform;
            var scaleBasisField = typeof(RectTransform).GetField("scaleBasis", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            scaleBasisField?.SetValue(nativeWindow.RectTransform, ScaleBasis.Normal);

            nativeWindow.RectTransform.IsFixedSize = false;
            nativeWindow.RectTransform.AbsoluteOffset = Point.Zero;
            nativeWindow.RectTransform.RelativeOffset = Vector2.Zero;
            nativeWindow.RectTransform.Anchor = Anchor.CenterLeft;
            nativeWindow.RectTransform.Pivot = Pivot.CenterLeft;

            nativeWindow.IgnoreLayoutGroups = true;
            nativeWindow.Color = Color.Transparent;
            nativeWindow.ApplyStyle(null);

            if (health.characterName?.Parent is not GUIComponent header) return;
            if (header.Parent is not GUILayoutGroup verticalLayout) return;

            verticalLayout.RectTransform.RelativeSize = Vector2.One;
            verticalLayout.Stretch = true;

            var rows = verticalLayout.Children.ToList();
            int headerIndex = rows.IndexOf(header);
            if (headerIndex < 0) return;

            header.RectTransform.RelativeSize = new Vector2(1f, HEADER_HEIGHT);

            GUIComponent? body = FindDirectChildContaining(verticalLayout, health.afflictionIconList);
            if (body != null)
            {
                int bodyIndex = rows.IndexOf(body);
                for (int i = headerIndex + 1; i < bodyIndex; i++)
                {
                    if (rows[i].IgnoreLayoutGroups) continue;
                    rows[i].RectTransform.RelativeSize = new Vector2(1f, i == headerIndex + 1 ? HEALTH_BAR_HEIGHT : SPACING_HEIGHT);
                }
            }

            if (body is GUILayoutGroup bodyArea)
            {
                bodyArea.RectTransform.RelativeSize = new Vector2(1f, BODY_HEIGHT);
                bodyArea.Stretch = true;
                foreach (var bodyPart in bodyArea.Children)
                {
                    if (bodyPart.IgnoreLayoutGroups) continue;
                    if (bodyPart is GUICustomComponent) bodyPart.RectTransform.RelativeSize = new Vector2(0.5f, 1f);
                    else if (bodyPart is GUIListBox) bodyPart.RectTransform.RelativeSize = new Vector2(0.4f, 1f);
                }
            }

            if (health.treatmentLayout != null && !health.treatmentLayout.IgnoreLayoutGroups)
            {
                health.treatmentLayout.RectTransform.RelativeSize = new Vector2(1f, TREATMENT_HEIGHT);
            }

            _affList = health.afflictionIconList;

            verticalLayout.RectTransform.RecalculateChildren(true, true);
        }

        private static GUIComponent? FindDirectChildContaining(GUIComponent root, GUIComponent? descendant)
        {
            if (descendant == null) return null;

            for (GUIComponent? node = descendant.Parent; node != null; node = node.Parent)
            {
                if (node.Parent == root) return node;
            }
            return null;
        }

        private void NormalizeOverflowingHeader(CharacterHealth health)
        {
            if (health.characterName is not GUITextBlock name) return;
            if (name.Parent is not GUIComponent header) return;
            if (name.RectTransform.RelativeSize.Y <= 1.01f) return;

            name.RectTransform.RelativeSize = Vector2.One;
            name.RectTransform.RelativeOffset = Vector2.Zero;
            name.RectTransform.AbsoluteOffset = Point.Zero;
            name.TextOffset = Vector2.Zero;
            name.TextAlignment = Alignment.Center;
            name.AutoScaleHorizontal = true;
            name.AutoScaleVertical = true;
            name.TextScale = 1f;

            var icon = header.Children.OfType<GUICustomComponent>().FirstOrDefault(c => c.Visible);
            if (icon == null) return;

            icon.RectTransform.RelativeSize = new Vector2(HEADER_ICON_WIDTH, 1f);
            icon.RectTransform.Anchor = Anchor.CenterLeft;
            icon.RectTransform.Pivot = Pivot.CenterLeft;
            icon.RectTransform.RelativeOffset = Vector2.Zero;
            icon.RectTransform.AbsoluteOffset = Point.Zero;

            if (!ReferenceEquals(_headerIcon, icon) || _headerIconHealth != health)
            {
                _headerIcon = icon;
                _headerIconHealth = health;
                _headerIconDraw = (spriteBatch, component) => DrawFittedHead(spriteBatch, component, health);
            }
            if (icon.OnDraw != _headerIconDraw)
            {
                icon.OnDraw = _headerIconDraw;
            }
        }

        private static void DrawFittedHead(SpriteBatch spriteBatch, GUICustomComponent component, CharacterHealth health)
        {
            float side = Math.Min(component.Rect.Width, component.Rect.Height);
            health.Character?.Info?.DrawIcon(spriteBatch, component.Rect.Center.ToVector2(), new Vector2(side, side));
        }

        private static void ReserveToolColumn(GUIFrame window, GUIFrame simView)
        {
            int viewWidth = simView.RectTransform.NonScaledSize.X;
            if (viewWidth <= 0) return;

            float reserved = Math.Clamp(SimulatorColumn.ColumnWidth / (float)viewWidth, 0f, 0.9f);
            window.RectTransform.RelativeSize = new Vector2(1f - reserved, 1f);
        }

        public void Update(Prefab target)
        {
            CurrentPrefab = target;
            ItemContentsPanel.SetTarget(target as ItemPrefab);

            if (ClinicalSimulatorManager.Patient == null || ClinicalSimulatorManager.Patient.Removed)
                ClinicalSimulatorManager.Initialize();
        }

        private static void ShowSimulationMenu(GUIFrame mainFrame, Prefab prefab, Limb? targetLimb)
        {
            activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu);
            activeAfflictionMenu = null;

            Vector2 mousePos = PlayerInput.MousePosition;
            int x = (int)mousePos.X;
            int y = (int)mousePos.Y;

            //if (x + MENU_WIDTH > GameMain.GraphicsWidth) x = GameMain.GraphicsWidth - MENU_WIDTH;
            //if (y + MENU_HEIGHT > GameMain.GraphicsHeight) y = GameMain.GraphicsHeight - MENU_HEIGHT;

            int relX = x - mainFrame.Rect.X;
            int relY = y - mainFrame.Rect.Y;

            activeAfflictionMenu = new GUIFrame(new RectTransform(new Point(MENU_WIDTH, MENU_HEIGHT), mainFrame.RectTransform) { AbsoluteOffset = new Point(relX, relY) }, style: "GUIFrame")
            {
                CanBeFocused = true,
                UserData = "SimMenu"
            };

            var menuLayout = new GUILayoutGroup(new RectTransform(new Vector2(0.9f, 0.9f), activeAfflictionMenu.RectTransform, Anchor.Center)) { Stretch = true, AbsoluteSpacing = 8 };

            string targetName = targetLimb != null ? targetLimb.type.ToString().ToUpper() : "OVERALL";
            string title = $"{prefab.Name().ToUpper()} ON {targetName}";

            var titleBlock = new GUITextBlock(new RectTransform(new Vector2(1f, 0.25f), menuLayout.RectTransform), title, font: GUIStyle.SubHeadingFont, textAlignment: Alignment.Center);
            titleBlock.Text = ToolBox.LimitString(titleBlock.Text, titleBlock.Font, titleBlock.Rect.Width);

            if (prefab is AfflictionPrefab affPrefab)
            {
                _ = new GUIButton(new RectTransform(new Vector2(1f, 0.18f), menuLayout.RectTransform), "SET MAX (100%)", style: "GUIButtonSmall")
                {
                    ToolTip = Texts.Get("sos.sim.set_max_tooltip", "Sets this affliction's strength to maximum."),
                    OnClicked = (_, _) => { ClinicalSimulatorManager.SetAfflictionStrength(affPrefab, affPrefab.MaxStrength, targetLimb); activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu); activeAfflictionMenu = null; return true; }
                };

                var sliderLayout = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.18f), menuLayout.RectTransform), isHorizontal: true) { Stretch = true, AbsoluteSpacing = 5 };
                _ = new GUITextBlock(new RectTransform(new Vector2(0.2f, 1f), sliderLayout.RectTransform), "VAL", font: GUIStyle.SmallFont);
                var slider = new GUIScrollBar(new RectTransform(new Vector2(0.8f, 1f), sliderLayout.RectTransform), barSize: 0.1f, style: "GUISlider")
                {
                    Step = 0.01f,
                    OnMoved = (sb, val) =>
                    {
                        ClinicalSimulatorManager.SetAfflictionStrength(affPrefab, val * affPrefab.MaxStrength, targetLimb);
                        return true;
                    }
                };

                var currentAff = targetLimb != null ?
                    ClinicalSimulatorManager.Patient?.CharacterHealth.GetAffliction(affPrefab.Identifier, targetLimb) :
                    ClinicalSimulatorManager.Patient?.CharacterHealth.GetAffliction(affPrefab.Identifier);

                if (currentAff != null) slider.BarScroll = currentAff.Strength / affPrefab.MaxStrength;

                _ = new GUIButton(new RectTransform(new Vector2(1f, 0.18f), menuLayout.RectTransform), "REMOVE", style: "GUIButtonSmall")
                {
                    ToolTip = Texts.Get("sos.sim.remove_tooltip", "Removes this affliction from the patient."),
                    OnClicked = (_, _) => { ClinicalSimulatorManager.RemoveAffliction(affPrefab, targetLimb); activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu); activeAfflictionMenu = null; return true; }
                };
            }
            else if (prefab is ItemPrefab itemPrefab)
            {
                _ = new GUITextBlock(new RectTransform(new Vector2(1f, 0.35f), menuLayout.RectTransform), "Simulate item usage on this limb.", font: GUIStyle.SmallFont, wrap: true, textAlignment: Alignment.Center);

                _ = new GUIButton(new RectTransform(new Vector2(1f, 0.25f), menuLayout.RectTransform), "USE / APPLY", style: "GUIButton")
                {
                    ToolTip = Texts.Get("sos.sim.apply_item_tooltip", "Simulates using this item on the patient to see its effects."),
                    OnClicked = (_, _) =>
                    {
                        ClinicalSimulatorManager.ApplyMockItem(itemPrefab, targetLimb);
                        activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu);
                        activeAfflictionMenu = null;
                        return true;
                    }
                };
            }

            _ = new GUIButton(new RectTransform(new Vector2(1f, 0.18f), menuLayout.RectTransform), "CLOSE", style: "GUIButtonSmall")
            {
                ToolTip = Texts.Get("sos.sim.close_button", "Closes this menu."),
                OnClicked = (_, _) => { activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu); activeAfflictionMenu = null; return true; }
            };
        }

        public void Dispose()
        {
            activeAfflictionMenu?.Parent?.RemoveChild(activeAfflictionMenu);
            activeAfflictionMenu = null;
            SimulatorColumn.Detach();

            _rootContainer?.RemoveFromGUIUpdateList();
            _rootContainer = null;

            GC.SuppressFinalize(this);
        }

        ~DummySimulator() => Dispose();
    }
}