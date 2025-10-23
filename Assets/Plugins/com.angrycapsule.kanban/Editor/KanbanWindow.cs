#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using com.angrycapsule.kanban.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace com.angrycapsule.kanban.Editor
{
    public class KanbanWindow : EditorWindow
    {
        [MenuItem("Window/Kanban Board")]
        public static void Open()
        {
            var wnd = GetWindow<KanbanWindow>();
            wnd.titleContent = new GUIContent("Kanban");
            wnd.Show();
        }

        private KanbanBoard _board;

        private VisualElement _root;
        private ScrollView _columnsScroll;
        private TextField _boardName;

        private VisualTreeAsset _uxWindow;
        private VisualTreeAsset _uxColumn;
        private VisualTreeAsset _uxCard;
        private StyleSheet _uss;

        private enum CardFilter { All, Bugs, Tasks }
        private CardFilter _currentFilter = CardFilter.All;
        private ToolbarMenu _filterMenu;

        // Assignee filtering and UI
        private string _currentAssigneeFilter = null; // null or empty => All
        private ToolbarMenu _assigneeFilterMenu;

        // Status filtering and UI
        private TaskStatus? _currentStatusFilter = null; // null => All statuses
        private ToolbarMenu _statusFilterMenu;

        private readonly Dictionary<KanbanColumn, ListView> _columnLists = new();

        private void CreateGUI()
        {
            // Load assets
            _uxWindow = LoadUxml("KanbanUxml/KanbanWindow");
            _uxColumn = LoadUxml("KanbanUxml/Column");
            _uxCard = LoadUxml("KanbanUxml/Card");
            _uss = LoadUss("KanbanUss/KanbanTheme");

            _root = _uxWindow.Instantiate();
            _root.styleSheets.Add(_uss);
            rootVisualElement.Add(_root);

            _columnsScroll = _root.Q<ScrollView>("columnsScroll");
            _boardName = _root.Q<TextField>("boardName");

            _root.Q<ToolbarButton>("newBoardBtn").clicked += () =>
            {
                _board = KanbanBoardProvider.CreateBoardAsset();
                BindBoard();
            };
            _root.Q<ToolbarButton>("loadBoardBtn").clicked += () =>
            {
                var b = KanbanBoardProvider.PickBoard();
                if (b != null)
                {
                    _board = b;
                    BindBoard();
                }
            };
            _root.Q<ToolbarButton>("saveBtn").clicked += SaveBoard;
            _root.Q<ToolbarButton>("addColumnBtn").clicked += AddColumn;

            // Filter menu setup (type)
            _filterMenu = _root.Q<ToolbarMenu>("filterMenu");
            if (_filterMenu != null)
            {
                void SetFilter(CardFilter f)
                {
                    _currentFilter = f;
                    _filterMenu.text = f switch { CardFilter.All => "Show: All", CardFilter.Bugs => "Show: Bugs", CardFilter.Tasks => "Show: Tasks", _ => "Show: All" };
                    RefreshAllColumns();
                }

                _filterMenu.menu.AppendAction("Show All", a => SetFilter(CardFilter.All), a => _currentFilter == CardFilter.All ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
                _filterMenu.menu.AppendAction("Show Only Bugs", a => SetFilter(CardFilter.Bugs), a => _currentFilter == CardFilter.Bugs ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
                _filterMenu.menu.AppendAction("Show Only Tasks", a => SetFilter(CardFilter.Tasks), a => _currentFilter == CardFilter.Tasks ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);

                // ensure text matches default
                _filterMenu.text = "Show: All";
            }

            // Filter menu setup (assignee)
            _assigneeFilterMenu = _root.Q<ToolbarMenu>("assigneeFilterMenu");
            RefreshAssigneeFilterMenu();

            // Filter menu setup (status)
            _statusFilterMenu = _root.Q<ToolbarMenu>("statusFilterMenu");
            RefreshStatusFilterMenu();

            TryAutoBindFirstBoard();
        }

        private void TryAutoBindFirstBoard()
        {
            if (_board)
            {
                BindBoard();
                return;
            }

            var guids = AssetDatabase.FindAssets("t:KanbanBoard");
            if (guids.Length > 0)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[0]);
                _board = AssetDatabase.LoadAssetAtPath<KanbanBoard>(path);
                BindBoard();
            }
        }

        private void BindBoard()
        {
            _columnsScroll.Clear();
            _columnLists.Clear();
            if (_board == null)
            {
                _boardName.value = "No Board";
                return;
            }

            _boardName.value = _board.BoardName;
            _boardName.RegisterValueChangedCallback(e =>
            {
                _board.BoardName = e.newValue;
                _board.MarkDirty();
            });

            // Refresh assignee filter menu with current board data
            RefreshAssigneeFilterMenu();

            foreach (var col in _board.Columns)
            {
                AddColumnView(col);
            }
        }

        private void AddColumn()
        {
            if (_board == null) return;
            var col = new KanbanColumn { Name = "New Column" };
            _board.Columns.Add(col);
            _board.MarkDirty();
            AddColumnView(col);
        }

        private void AddColumnView(KanbanColumn col)
        {
            var colVE = _uxColumn.Instantiate();
            colVE.styleSheets.Add(_uss);

            var nameField = colVE.Q<TextField>("colName");
            nameField.value = col.Name;
            nameField.RegisterValueChangedCallback(e =>
            {
                col.Name = e.newValue;
                _board.MarkDirty();
            });

            var removeBtn = colVE.Q<Button>("removeColumnBtn");
            removeBtn.clicked += () =>
            {
                if (EditorUtility.DisplayDialog("Remove Column", $"Remove '{col.Name}'?", "Remove", "Cancel"))
                {
                    _board.Columns.Remove(col);
                    _board.MarkDirty();
                    _columnLists.Remove(col);
                    colVE.RemoveFromHierarchy();
                }
            };

            var addCardBtn = colVE.Q<Button>("addCardBtn");
            var list = colVE.Q<ListView>("cardsList");

            // ListView setup
            list.reorderable = _currentFilter == CardFilter.All;
            list.selectionType = SelectionType.Single;

            // Make cards auto-size to their content instead of a tiny fixed row height
            list.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            // Do NOT set fixedItemHeight when using DynamicHeight virtualization.
            // Unity (6000+) requires fixedItemHeight to be positive; leaving it unset enables per-item dynamic heights.

            list.itemsSource = GetVisibleCards(col);
            list.makeItem = () => _uxCard.Instantiate();
            list.bindItem = (e, i) =>
            {
                var src = list.itemsSource as List<KanbanCard>;
                var card = src != null ? src[i] : GetVisibleCards(col)[i];
                BindCardVE(e, card, list, col);
            };
            list.unbindItem = (e, i) => { }; // noop

            list.itemsAdded += idxs => { _board.MarkDirty(); };
            list.itemsRemoved += idxs => { _board.MarkDirty(); };
            list.itemIndexChanged += (oldIdx, newIdx) => { _board.MarkDirty(); };

            addCardBtn.clicked += () =>
            {
                var c = new KanbanCard("New Task");
                col.Cards.Add(c);
                ApplyFilterToColumn(col, list);
                _board.MarkDirty();
            };

            // Drag-and-drop между столбцами
            SetupColumnDropZone(colVE, col, list);

            _columnsScroll.Add(colVE);
            _columnLists[col] = list;
            // initial filter apply to ensure correct state
            ApplyFilterToColumn(col, list);
        }

        private void BindCardVE(VisualElement cardVE, KanbanCard card, ListView parentList, KanbanColumn ownerColumn)
        {
            var title = cardVE.Q<TextField>("title");
            var details = cardVE.Q<Foldout>("details");
            var prio = cardVE.Q<EnumField>("priority");
            var typeField = cardVE.Q<EnumField>("type");
            var est = cardVE.Q<FloatField>("estimate");
            var desc = cardVE.Q<TextField>("description");
            var remove = cardVE.Q<Button>("removeCardBtn");
            var addAttach = cardVE.Q<Button>("addAttachmentBtn");
            var attachList = cardVE.Q<VisualElement>("attachmentsList");

            // Expand details by default so card content is visible
            if (details != null) details.value = true;
            // Apply type-specific styling to the card background
            ApplyTypeClass(cardVE, card.Type);

            // Build assignee UI at the top of details
            if (details != null)
            {
                BuildAssigneeUI(details, card, ownerColumn, parentList);
            }

            title.value = card.Title;
            title.RegisterValueChangedCallback(e =>
            {
                card.Title = e.newValue;
                _board.MarkDirty();
            });

            if (typeField != null)
            {
                typeField.Init(card.Type);
                typeField.value = card.Type;
                // ensure visual style matches current type
                ApplyTypeClass(cardVE, card.Type);
                typeField.RegisterValueChangedCallback(e =>
                {
                    card.Type = (TaskType)e.newValue;
                    _board.MarkDirty();
                    // Update visual style
                    ApplyTypeClass(cardVE, card.Type);
                    // Re-apply filter for this column in case the card becomes hidden/shown
                    ApplyFilterToColumn(ownerColumn, parentList);
                });
            }

            // Status binding
            var statusField = cardVE.Q<EnumField>("status");
            if (statusField != null)
            {
                statusField.Init(card.Status);
                statusField.value = card.Status;
                statusField.label = "Status";
                statusField.RegisterValueChangedCallback(e =>
                {
                    card.Status = (TaskStatus)e.newValue;
                    _board.MarkDirty();
                    // Re-apply filter for this column in case the card becomes hidden/shown by status filter
                    ApplyFilterToColumn(ownerColumn, parentList);
                });
            }

            prio.Init(card.Priority);
            prio.value = card.Priority;
            prio.RegisterValueChangedCallback(e =>
            {
                card.Priority = (Priority)e.newValue;
                _board.MarkDirty();
            });

            est.value = card.EstimateHours;
            est.RegisterValueChangedCallback(e =>
            {
                card.EstimateHours = e.newValue;
                _board.MarkDirty();
            });

            desc.value = card.Description;
            desc.multiline = true;
            desc.RegisterValueChangedCallback(e =>
            {
                card.Description = e.newValue;
                _board.MarkDirty();
            });

            // attachments UI
            RefreshAttachmentsUI(attachList, card);
            addAttach.clicked += () =>
            {
                EditorGUIUtility.ShowObjectPicker<Object>(null, false, "", 0);
            };

            // простой способ: кнопка открывает диалог выбора
            addAttach.clicked += () =>
            {
                var path = EditorUtility.OpenFilePanel("Pick asset (project path only)", Application.dataPath, "");
                if (!string.IsNullOrEmpty(path) && path.StartsWith(Application.dataPath))
                {
                    var rel = "Assets" + path.Replace(Application.dataPath, "");
                    var obj = AssetDatabase.LoadAssetAtPath<Object>(rel);
                    if (obj != null)
                    {
                        var ar = new AssetRef();
                        ar.Set(obj);
                        card.Attachments.Add(ar);
                        RefreshAttachmentsUI(attachList, card);
                        _board.MarkDirty();
                    }
                }
            };

            remove.clicked += () =>
            {
                if (EditorUtility.DisplayDialog("Remove Card", $"Remove '{card.Title}'?", "Remove", "Cancel"))
                {
                    ownerColumn.Cards.Remove(card);
                    parentList.Rebuild();
                    _board.MarkDirty();
                }
            };

            // DnD handle
            SetupCardDrag(cardVE, card, ownerColumn);
        }

        private void RefreshAttachmentsUI(VisualElement container, KanbanCard card)
        {
            container.Clear();
            foreach (var a in card.Attachments.ToList())
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                var obj = a.Load();
                var field = new ObjectField { value = obj, allowSceneObjects = false };
                var rm = new Button(() =>
                {
                    card.Attachments.Remove(a);
                    RefreshAttachmentsUI(container, card);
                    _board.MarkDirty();
                }) { text = "×" };
                field.RegisterValueChangedCallback(e =>
                {
                    var ar = a;
                    if (e.newValue == null)
                    {
                        card.Attachments.Remove(ar);
                    }
                    else ar.Set(e.newValue as Object);

                    RefreshAttachmentsUI(container, card);
                    _board.MarkDirty();
                });
                row.Add(field);
                row.Add(rm);
                container.Add(row);
            }
        }

        private void SetupColumnDropZone(VisualElement colVE, KanbanColumn targetColumn, ListView targetList)
        {
            colVE.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (DragAndDrop.GetGenericData("KANBAN_CARD") != null)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                    evt.StopPropagation();
                }
            });

            colVE.RegisterCallback<DragPerformEvent>(evt =>
            {
                var data = DragAndDrop.GetGenericData("KANBAN_CARD") as DragPayload;
                if (data == null) return;

                // удалить из старого столбца
                data.SourceColumn.Cards.Remove(data.Card);

                // вставить в целевой
                targetColumn.Cards.Add(data.Card);

                // обновить UI
                RefreshAllColumns();

                _board.MarkDirty();
                DragAndDrop.AcceptDrag();
                DragAndDrop.SetGenericData("KANBAN_CARD", null);
                evt.StopPropagation();
            });
        }

        private class DragPayload
        {
            public KanbanCard Card;
            public KanbanColumn SourceColumn;

            public DragPayload(KanbanCard card, KanbanColumn sourceColumn)
            {
                Card = card;
                SourceColumn = sourceColumn;
            }
        }

        private void SetupCardDrag(VisualElement cardVE, KanbanCard card, KanbanColumn ownerColumn)
        {
            cardVE.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData("KANBAN_CARD", new DragPayload(card, ownerColumn));
                DragAndDrop.objectReferences = Array.Empty<Object>();
                DragAndDrop.StartDrag(card.Title);
                evt.StopPropagation();
            });
        }

        private List<KanbanCard> GetVisibleCards(KanbanColumn col)
        {
            IEnumerable<KanbanCard> q = col.Cards;
            // Type filter
            switch (_currentFilter)
            {
                case CardFilter.Bugs:
                    q = q.Where(c => c.Type == TaskType.Bug);
                    break;
                case CardFilter.Tasks:
                    q = q.Where(c => c.Type == TaskType.Task);
                    break;
                case CardFilter.All:
                default:
                    break;
            }
            // Assignee filter
            if (!string.IsNullOrEmpty(_currentAssigneeFilter))
            {
                q = q.Where(c => string.Equals(c.Assignee, _currentAssigneeFilter, StringComparison.Ordinal));
            }
            // Status filter
            if (_currentStatusFilter.HasValue)
            {
                var st = _currentStatusFilter.Value;
                q = q.Where(c => c.Status == st);
            }
            return q.ToList();
        }

        private void ApplyFilterToColumn(KanbanColumn col, ListView list)
        {
            list.itemsSource = GetVisibleCards(col);
            list.reorderable = _currentFilter == CardFilter.All && string.IsNullOrEmpty(_currentAssigneeFilter) && !_currentStatusFilter.HasValue;
            list.Rebuild();
        }

        private void RefreshAllColumns()
        {
            foreach (var kvp in _columnLists)
            {
                ApplyFilterToColumn(kvp.Key, kvp.Value);
            }
        }

        private void ApplyTypeClass(VisualElement cardVE, TaskType type)
        {
            // Get the visual root of the card that actually has the 'card' class
            var root = cardVE.Q<VisualElement>(className: "card") ?? cardVE;
            root.EnableInClassList("card--task", type == TaskType.Task);
            root.EnableInClassList("card--bug", type == TaskType.Bug);
        }

        private void BuildAssigneeUI(Foldout details, KanbanCard card, KanbanColumn ownerColumn, ListView parentList)
        {
            // Container for assignee selection only (no creation here)
            var container = new VisualElement();
            container.style.flexDirection = FlexDirection.Row;
            container.style.alignItems = Align.Center;

            // Options: Unassigned + board assignees
            var options = new List<string> { "Unassigned" };
            if (_board != null && _board.Assignees != null)
                options.AddRange(_board.Assignees);

            // Ensure current value is valid; if not present in the list, fallback to Unassigned
            string current = string.IsNullOrEmpty(card.Assignee) ? "Unassigned" : card.Assignee;
            if (!options.Contains(current)) current = "Unassigned";

            var assigneePopup = new PopupField<string>("Assignee", options, current);
            assigneePopup.style.flexGrow = 1;
            assigneePopup.RegisterValueChangedCallback(e =>
            {
                var val = e.newValue;
                card.Assignee = val == "Unassigned" ? null : val;
                _board.MarkDirty();
                ApplyFilterToColumn(ownerColumn, parentList);
            });

            container.Add(assigneePopup);

            // Insert near the top: after Type field if present
            int insertIndex = 0;
            var typeField = details.Q<EnumField>("type");
            if (typeField != null)
                insertIndex = Mathf.Max(0, details.IndexOf(typeField) + 1);
            details.Insert(insertIndex, container);
        }

        private void RefreshAssigneeFilterMenu()
        {
            if (_assigneeFilterMenu == null) return;
            _assigneeFilterMenu.menu.MenuItems().Clear();

            void SetAssignee(string name)
            {
                _currentAssigneeFilter = string.IsNullOrEmpty(name) ? null : name;
                _assigneeFilterMenu.text = _currentAssigneeFilter == null ? "Assignee: All" : $"Assignee: {_currentAssigneeFilter}";
                RefreshAllColumns();
            }

            // All option
            _assigneeFilterMenu.menu.AppendAction("All", a => SetAssignee(null), a => _currentAssigneeFilter == null ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);

            // Per-assignee options
            if (_board != null && _board.Assignees != null)
            {
                foreach (var name in _board.Assignees)
                {
                    string local = name; // capture
                    _assigneeFilterMenu.menu.AppendAction(local, a => SetAssignee(local), a => _currentAssigneeFilter == local ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
                }
            }

            // ensure default text
            _assigneeFilterMenu.text = _currentAssigneeFilter == null ? "Assignee: All" : $"Assignee: {_currentAssigneeFilter}";
        }

        private void RefreshStatusFilterMenu()
        {
            if (_statusFilterMenu == null) return;
            _statusFilterMenu.menu.MenuItems().Clear();

            void SetStatus(TaskStatus? st)
            {
                _currentStatusFilter = st;
                _statusFilterMenu.text = _currentStatusFilter.HasValue ? $"Status: {_currentStatusFilter.Value}" : "Status: All";
                RefreshAllColumns();
            }

            // All option
            _statusFilterMenu.menu.AppendAction("All", a => SetStatus(null), a => !_currentStatusFilter.HasValue ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);

            // Specific statuses
            foreach (TaskStatus st in Enum.GetValues(typeof(TaskStatus)))
            {
                var local = st; // capture
                _statusFilterMenu.menu.AppendAction(local.ToString(), a => SetStatus(local), a => (_currentStatusFilter.HasValue && _currentStatusFilter.Value.Equals(local)) ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }

            // ensure default text
            _statusFilterMenu.text = _currentStatusFilter.HasValue ? $"Status: {_currentStatusFilter.Value}" : "Status: All";
        }

        private void SaveBoard()
        {
            if (_board == null) return;
            _board.MarkDirty();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ShowNotification(new GUIContent("Kanban saved"));
        }

        private VisualTreeAsset LoadUxml(string relative)
        {
            var path = FindAssetPath<VisualTreeAsset>(relative);
            return AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
        }

        private StyleSheet LoadUss(string relative)
        {
            var path = FindAssetPath<StyleSheet>(relative);
            return AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
        }

        private string FindAssetPath<T>(string endsWithNoExt) where T : Object
        {
            var guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (path.Replace("\\", "/").EndsWith($"{endsWithNoExt}.uxml") ||
                    path.Replace("\\", "/").EndsWith($"{endsWithNoExt}.uss"))
                    return path;
            }

            // fallback to package relative path
            return
                $"Plugins/com.angrycapsule.kanban/{(typeof(T) == typeof(StyleSheet) ? "Editor/KanbanUss" : "Editor/KanbanUxml")}/{System.IO.Path.GetFileName(endsWithNoExt)}.{(typeof(T) == typeof(StyleSheet) ? "uss" : "uxml")}";
        }
    }
}
#endif