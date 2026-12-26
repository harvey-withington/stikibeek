// Size and idle-cost measurement only: a loopback web server. Has no tray icon, window or capture.
package main

import "net/http"

func main() {
	http.HandleFunc("/", func(w http.ResponseWriter, r *http.Request) { w.Write([]byte("ok")) })
	http.ListenAndServe("127.0.0.1:8798", nil)
}
