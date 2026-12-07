using Project.Assets._Project._Scripts.Cosmetics;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Lobby Customize screen: a tab per slot, the slot's items as picture tiles with their price or state, a turnable
    // preview of the picked item on its team's model, the points balance and one action for the picked item (buy,
    // then equip). Items the player can't afford are dimmed and a purchase asks first, since points aren't refunded.
    // It covers the lobby menu; Back or the pause key closes the confirm first, then returns to the lobby menu.
    public class CustomizeMenuHUD : MonoBehaviour
    {
        [Inject] private readonly LobbyMenuState _state;
        [Inject] private readonly CosmeticProfileService _profile;
        [Inject] private readonly ICosmeticPreview _preview;
        [Inject] private readonly MenuButtonInput _menuButtons;
        [Inject] private readonly SettingsMenuState _settingsMenu;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private OptionList _slotList;
        [SerializeField] private OptionList _itemList;
        // its fixed column count sets the gamepad navigation rows
        [SerializeField] private GridLayoutGroup _itemGrid;
        [SerializeField] private CoverImage _previewImage;
        // keeps the preview at the view's aspect, so nothing of the model is cropped
        [SerializeField] private AspectRatioFitter _previewFitter;
        [SerializeField] private DragRotateArea _previewRotateArea;
        // the picked item's name and state, above the preview
        [SerializeField] private TMP_Text _itemNameText;
        [SerializeField] private TMP_Text _pointsText;
        [SerializeField] private Button _actionButton;
        [SerializeField] private TMP_Text _actionButtonLabel;
        [SerializeField] private Button _backButton;
        // says why a purchase was refused; empty otherwise
        [SerializeField] private TMP_Text _messageText;
        [SerializeField] private ConfirmDialog _confirmDialog;
        [SerializeField] private LocalizedString _catcherWeaponLabel = new("UI_Lobby", "Customize.Slot.CatcherWeapon");
        [SerializeField] private LocalizedString _catcherOutfitLabel = new("UI_Lobby", "Customize.Slot.CatcherOutfit");
        [SerializeField] private LocalizedString _runnerOutfitLabel = new("UI_Lobby", "Customize.Slot.RunnerOutfit");
        // the picked item's title: {name} is the item name, {status} its price, "Owned" or "Equipped"
        [SerializeField] private LocalizedString _itemLabelFormat = new("UI_Lobby", "Customize.ItemLabel");
        // {points} is the price
        [SerializeField] private LocalizedString _priceFormat = new("UI_Lobby", "Customize.Price");
        [SerializeField] private LocalizedString _ownedLabel = new("UI_Lobby", "Customize.Owned");
        [SerializeField] private LocalizedString _equippedLabel = new("UI_Lobby", "Customize.Equipped");
        // {points} is the balance
        [SerializeField] private LocalizedString _pointsFormat = new("UI_Lobby", "Customize.Points");
        // {price} is the price
        [SerializeField] private LocalizedString _buyFormat = new("UI_Lobby", "Customize.Buy");
        // the action for an item the balance doesn't cover; {points} is how many more points are needed
        [SerializeField] private LocalizedString _needMoreFormat = new("UI_Lobby", "Customize.NeedMore");
        // {item} is the item name, {price} its price
        [SerializeField] private LocalizedString _buyConfirmFormat = new("UI_Lobby", "Customize.BuyConfirm");
        [SerializeField] private LocalizedString _buyConfirmLabel = new("UI_Lobby", "Customize.BuyConfirm.Confirm");
        [SerializeField] private LocalizedString _buyCancelLabel = new("UI_Lobby", "Customize.BuyConfirm.Cancel");
        [SerializeField] private LocalizedString _equipLabel = new("UI_Lobby", "Customize.Equip");
        [SerializeField] private LocalizedString _equippedActionLabel = new("UI_Lobby", "Customize.EquippedAction");
        // {points} is how many more points are needed
        [SerializeField] private LocalizedString _notEnoughPointsFormat = new("UI_Lobby", "Customize.NotEnoughPoints");

        private readonly List<(int id, string label)> _optionBuffer = new();
        private readonly List<CosmeticItem> _items = new();
        private readonly List<List<Selectable>> _navigationRows = new();
        private readonly Dictionary<string, object> _textArguments = new();
        // the slot tabs in their on-screen order, for LB/RB stepping
        private readonly List<CosmeticSlot> _slotOrder = new() { CosmeticSlot.CatcherWeapon, CosmeticSlot.CatcherOutfit, CosmeticSlot.RunnerOutfit };
        private CosmeticSlot _currentSlot = CosmeticSlot.CatcherWeapon;
        private CosmeticItem _pickedItem;
        // kept apart from the picked item, so nothing picked behind the confirm changes what is bought
        private CosmeticItem _pendingPurchase;

        private void Start()
        {
            _state.OnCustomizeOpenChanged += HandleCustomizeOpenChanged;
            _state.OnCustomizeBackRequested += HandleBackRequested;
            _confirmDialog.OnClosed += HandleConfirmClosed;
            _profile.OnChanged += HandleProfileChanged;
            _slotList.OnOptionClicked += HandleSlotClicked;
            _itemList.OnOptionClicked += HandleItemClicked;
            _actionButton.onClick.AddListener(UsePickedItem);
            _backButton.onClick.AddListener(Close);
            _previewRotateArea.OnRotated += HandlePreviewRotated;
            _menuButtons.OnTabStepped += HandleTabStepped;
            _languageService.OnLanguageChanged += HandleLanguageChanged;

            _optionBuffer.Clear();
            foreach (var slot in _slotOrder) _optionBuffer.Add(((int)slot, GetSlotLabel(slot)));
            _slotList.Build(_optionBuffer);
            ShowSlot(_currentSlot);
            HandleCustomizeOpenChanged(_state.IsCustomizeOpen);
        }

        private void HandleCustomizeOpenChanged(bool isOpen)
        {
            if (isOpen == _panel.IsShown) return;

            if (isOpen)
            {
                // starts on the equipped item facing front, with the balance as it is now
                _preview.ResetRotation();
                _preview.ToggleShown(true);
                var view = _preview.View;
                _previewFitter.aspectRatio = (float)view.width / view.height;
                _previewImage.ChangeTexture(view);
                ShowSlot(_currentSlot);
                _panel.Show();
                _slotList.FocusSelected();
            }
            else
            {
                // hidden first, so the closing confirm doesn't hand focus back to this screen
                _panel.Hide();
                _confirmDialog.Close();
                _preview.ToggleShown(false);
            }

            _previewRotateArea.ToggleInput(isOpen);
        }

        private void HandleSlotClicked(int slotId) => ShowSlot((CosmeticSlot)slotId);

        // LB/RB walk the slot tabs round while this screen is up (and no settings menu is over it), and the focus follows
        private void HandleTabStepped(int step)
        {
            if (!_panel.IsShown || _settingsMenu.IsOpen || _confirmDialog.IsOpen) return;

            int current = Mathf.Max(0, _slotOrder.IndexOf(_currentSlot));
            ShowSlot(_slotOrder[(current + step + _slotOrder.Count) % _slotOrder.Count]);
            _slotList.FocusSelected();
        }

        private string GetSlotLabel(CosmeticSlot slot) => slot switch
        {
            CosmeticSlot.CatcherWeapon => _catcherWeaponLabel.GetLocalizedString(),
            CosmeticSlot.CatcherOutfit => _catcherOutfitLabel.GetLocalizedString(),
            _ => _runnerOutfitLabel.GetLocalizedString()
        };

        // the tabs and tiles are relabelled in place, so the pick and focus stay; a shown refusal message or open confirm keeps its text
        private void HandleLanguageChanged()
        {
            foreach (var slot in _slotOrder) _slotList.ChangeLabel((int)slot, GetSlotLabel(slot));
            RefreshItemLabels();
            RefreshDetails();
        }

        private void RefreshItemLabels()
        {
            foreach (var item in _items) _itemList.ChangeLabel(item.Id, GetItemStatus(item));
        }

        private void ShowSlot(CosmeticSlot slot)
        {
            _currentSlot = slot;
            _slotList.Select((int)slot);
            _profile.Catalog.CopyItems(slot, _items);

            _optionBuffer.Clear();
            foreach (var item in _items) _optionBuffer.Add((item.Id, GetItemStatus(item)));
            _itemList.Build(_optionBuffer);
            foreach (var item in _items) _itemList.ChangePreview(item.Id, _preview.GetThumbnail(item));
            RefreshAffordability();

            PickItem(_profile.GetEquipped(slot));
            LinkNavigation();
        }

        private void HandleItemClicked(int itemId)
        {
            var item = _items.Find(candidate => candidate.Id == itemId);
            if (item != null) PickItem(item);
        }

        private void PickItem(CosmeticItem item)
        {
            _pickedItem = item;
            _itemList.Select(item != null ? item.Id : CosmeticProfile.NoItem);
            _preview.Show(item);
            ShowMessage(string.Empty);
            RefreshDetails();
        }

        private void HandlePreviewRotated(float degrees) => _preview.Rotate(degrees);

        // Buy when not owned yet, equip when owned; the profile refuses what isn't allowed
        private void UsePickedItem()
        {
            if (_pickedItem == null) return;

            if (_profile.IsOwned(_pickedItem))
            {
                _profile.TryEquip(_pickedItem);
                return;
            }

            if (_profile.CheckPurchase(_pickedItem) == PurchaseResult.NotEnoughPoints)
            {
                _textArguments.Clear();
                _textArguments["points"] = GetMissingPoints(_pickedItem);
                ShowMessage(_notEnoughPointsFormat.GetLocalizedString(_textArguments));
                return;
            }

            _pendingPurchase = _pickedItem;
            _textArguments.Clear();
            _textArguments["item"] = _pickedItem.GetDisplayName();
            _textArguments["price"] = _pickedItem.Price;
            _confirmDialog.Open(_buyConfirmFormat.GetLocalizedString(_textArguments), BuyPendingPurchase,
                _buyConfirmLabel.GetLocalizedString(), _buyCancelLabel.GetLocalizedString());
        }

        private void BuyPendingPurchase()
        {
            var item = _pendingPurchase;
            _pendingPurchase = null;
            if (item != null) _profile.TryBuy(item);
        }

        // focus returns to the action, which says Equip after a purchase
        private void HandleConfirmClosed()
        {
            if (_panel.IsShown) _actionButton.Select();
        }

        private void HandleBackRequested()
        {
            if (_confirmDialog.IsOpen) _confirmDialog.Close();
            else Close();
        }

        private void HandleProfileChanged()
        {
            RefreshItemLabels();
            RefreshAffordability();
            // an equip in another slot also changes what the preview model wears
            _preview.Show(_pickedItem);
            ShowMessage(string.Empty);
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            _textArguments.Clear();
            _textArguments["points"] = _profile.Points;
            _pointsText.text = _pointsFormat.GetLocalizedString(_textArguments);
            _actionButtonLabel.text = GetActionLabel(_pickedItem);
            _actionButton.interactable = _pickedItem != null && CanAfford(_pickedItem);
            _itemNameText.text = _pickedItem != null ? FormatItemLabel(_pickedItem) : string.Empty;
        }

        private string FormatItemLabel(CosmeticItem item)
        {
            // the status is worked out first, since a price fills the same arguments
            string status = GetItemStatus(item);
            _textArguments.Clear();
            _textArguments["name"] = item.GetDisplayName();
            _textArguments["status"] = status;
            return _itemLabelFormat.GetLocalizedString(_textArguments);
        }

        private void RefreshAffordability()
        {
            foreach (var item in _items) _itemList.ToggleDimmed(item.Id, !CanAfford(item));
        }

        // owned items count as affordable, so only the ones the balance can't buy yet are dimmed
        private bool CanAfford(CosmeticItem item) => _profile.IsOwned(item) || _profile.CheckPurchase(item) != PurchaseResult.NotEnoughPoints;

        private int GetMissingPoints(CosmeticItem item) => item.Price - _profile.Points;

        private string GetItemStatus(CosmeticItem item)
        {
            if (_profile.IsEquipped(item)) return _equippedLabel.GetLocalizedString();
            if (_profile.IsOwned(item)) return _ownedLabel.GetLocalizedString();

            _textArguments.Clear();
            _textArguments["points"] = item.Price;
            return _priceFormat.GetLocalizedString(_textArguments);
        }

        private string GetActionLabel(CosmeticItem item)
        {
            if (item == null) return string.Empty;
            if (_profile.IsEquipped(item)) return _equippedActionLabel.GetLocalizedString();
            if (_profile.IsOwned(item)) return _equipLabel.GetLocalizedString();

            _textArguments.Clear();
            if (CanAfford(item))
            {
                _textArguments["price"] = item.Price;
                return _buyFormat.GetLocalizedString(_textArguments);
            }

            _textArguments["points"] = GetMissingPoints(item);
            return _needMoreFormat.GetLocalizedString(_textArguments);
        }

        private void ShowMessage(string message)
        {
            if (_messageText != null) _messageText.text = message;
        }

        // tabs, then the item grid row by row, then the action and back; the first item row goes up to the open tab
        private void LinkNavigation()
        {
            _navigationRows.Clear();
            var slotRow = new List<Selectable>();
            _slotList.AddSelectables(slotRow);
            _navigationRows.Add(slotRow);

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_slotList.transform);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_itemGrid.transform);
            _itemList.AddSelectableRows(_navigationRows, Mathf.Max(1, _itemGrid.constraintCount));
            bool hasItemRows = _navigationRows.Count > 1;

            _navigationRows.Add(new List<Selectable> { _actionButton, _backButton });
            EUtils.UI.LinkNavigation(_navigationRows);

            var openTab = _slotList.GetSelectedSelectable();
            if (hasItemRows && openTab != null) EUtils.UI.SetNavigationUp(_navigationRows[1], openTab);
        }

        private void Close() => _state.ToggleCustomizeOpen(false);

        private void OnDestroy()
        {
            _state.OnCustomizeOpenChanged -= HandleCustomizeOpenChanged;
            _state.OnCustomizeBackRequested -= HandleBackRequested;
            _confirmDialog.OnClosed -= HandleConfirmClosed;
            _profile.OnChanged -= HandleProfileChanged;
            _slotList.OnOptionClicked -= HandleSlotClicked;
            _itemList.OnOptionClicked -= HandleItemClicked;
            _actionButton.onClick.RemoveListener(UsePickedItem);
            _backButton.onClick.RemoveListener(Close);
            _previewRotateArea.OnRotated -= HandlePreviewRotated;
            _menuButtons.OnTabStepped -= HandleTabStepped;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
        }
    }
}
