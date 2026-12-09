window.reviewEditor = (() => {
  const request = (target, method, ...args) =>
    new Promise((resolve, reject) => {
      target[method](...args, resolve, (error) =>
        reject(new Error(error.msg || String(error))),
      );
    });

  const load = (data) =>
    new Promise((resolve, reject) =>
      TXTextControl.loadDocument(
        TXTextControl.StreamType.WordprocessingML,
        data,
        resolve,
        undefined,
        (e) => reject(new Error(e.msg)),
      ),
    );
  return {
    async initialize(data, userName, canReview) {
      await new Promise((resolve) => {
        TXTextControl.init({
          containerID: "contractEditor",
          webSocketURL:
            (location.protocol === "https:" ? "wss://" : "ws://") +
            location.host +
            "/api/TXWebSocket",
          editorSettings: {
            culture: "en-US",
            uiCulture: "en-US",
            userNames: [userName],
          },
        });
        TXTextControl.addEventListener("textControlLoaded", resolve);
      });
      await load(data);
      if (canReview) await this.startTracking();
      else await this.readOnly();
    },
    save() {
      return new Promise((resolve, reject) =>
        TXTextControl.saveDocument(
          TXTextControl.StreamType.WordprocessingML,
          (result) => resolve(result.data),
          undefined,
          (e) => reject(new Error(e.msg)),
        ),
      );
    },
    readOnly() {
      return request(
        TXTextControl,
        "setEditMode",
        TXTextControl.EditMode.ReadAndSelect,
      );
    },
    async loadFinal(data) {
      await load(data);
      await this.readOnly();
    },
    showComments() {
      TXTextControl.showSideBar(TXTextControl.SideBarType.Comments);
    },
    dispose() {
      TXTextControl.removeFromDom();
    },
    async startTracking() {
      await request(TXTextControl, "setIsTrackChangesEnabled", true);
      TXTextControl.showSideBar(TXTextControl.SideBarType.TrackChanges);
    },
    async suggestPayment() {
      // Selection offsets count each paragraph break once; getText uses CRLF.
      const text = (await request(TXTextControl, "getText")).replace(
        /\r\n/g,
        "\r",
      );
      const start = text.indexOf("30 days");
      if (start < 0)
        throw new Error("The original 30-day term is no longer present.");
      await request(TXTextControl.selection, "setStart", start);
      await request(TXTextControl.selection, "setLength", 7);
      await request(TXTextControl.selection, "setText", "45 days");
      const main = await request(TXTextControl.textParts, "getMainText");
      await request(
        main.comments,
        "addAtPosition",
        "Please confirm the proposed 45-day payment period.",
        start + 1,
        7,
      );
      TXTextControl.showSideBar(TXTextControl.SideBarType.TrackChanges);
      return "Proposed 45-day terms recorded as tracked changes, with a reviewer comment.";
    },
  };
})();
